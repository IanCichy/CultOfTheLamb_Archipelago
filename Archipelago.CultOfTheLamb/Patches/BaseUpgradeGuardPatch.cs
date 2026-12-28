using System;
using System.Reflection;
using HarmonyLib;
using Lamb.UI;

namespace Archipelago.CultOfTheLamb.Patches;

// Guards the Temple upgrade cutscene, BiomeBaseManager.UpgradeBase.
// Holds an upgrade until the base and player are ready, and never builds a lower tier.
// Rebuilds a base that's behind the highest tier owned.
// Gives control back if the cutscene throws.
[HarmonyPatch]
internal static class BaseUpgradeGuardPatch
{
    // One upgrade waiting until the base and player are ready (no Temple yet, mid-teleport)
    // A later tier replaces it
    private static UpgradeSystem.Type? deferred;

    private static bool loggedWaiting;

    // Once per session. A repair that doesn't take would replay the cutscene every tick
    private static bool repairAttempted;

    private static readonly MethodInfo UpgradeBaseMethod =
        AccessTools.Method(typeof(BiomeBaseManager), "UpgradeBase");

    // Only Temple tiers start the cutscene (BiomeBaseManager (:904-910))
    private static bool StartsTheRoutine(UpgradeSystem.Type type) =>
        TierOf(type) > 0;

    private static int TierOf(UpgradeSystem.Type type) => type switch
    {
        UpgradeSystem.Type.Building_Temple2 => 2,
        UpgradeSystem.Type.Temple_III => 3,
        UpgradeSystem.Type.Temple_IV => 4,
        _ => 0,
    };

    // Tier of the Temple standing in the base, 0 if there is none
    private static int CurrentTier()
    {
        var temples = StructureManager.GetAllStructuresOfType<Structures_Temple>();
        if (temples == null || temples.Count == 0)
        {
            return 0;
        }

        return temples[0]?.Data?.Type switch
        {
            StructureBrain.TYPES.TEMPLE_IV => 4,
            StructureBrain.TYPES.TEMPLE_III => 3,
            StructureBrain.TYPES.TEMPLE_II => 2,
            _ => 1,
        };
    }

    // Highest Temple tier unlocked, else null (UpgradeSystem.Type has no None)
    private static UpgradeSystem.Type? HighestOwnedTier()
    {
        if (UpgradeSystem.GetUnlocked(UpgradeSystem.Type.Temple_IV))
        {
            return UpgradeSystem.Type.Temple_IV;
        }

        if (UpgradeSystem.GetUnlocked(UpgradeSystem.Type.Temple_III))
        {
            return UpgradeSystem.Type.Temple_III;
        }

        if (UpgradeSystem.GetUnlocked(UpgradeSystem.Type.Building_Temple2))
        {
            return UpgradeSystem.Type.Building_Temple2;
        }

        return null;
    }

    // The cutscene needs a Shrine and a Temple (BiomeBaseManager (:920, :994)) and no blocked menus
    // A new save has a Shrine but no Temple
    private static bool BaseIsReady()
    {
        if (BuildingShrine.Shrines == null || BuildingShrine.Shrines.Count == 0)
        {
            return false;
        }

        var temples = StructureManager.GetAllStructuresOfType<Structures_Temple>();
        if (temples == null || temples.Count == 0)
        {
            return false;
        }

        var ui = MonoSingleton<UIManager>.Instance;
        return ui == null || !ui.ForceBlockMenus;
    }

    // Every player is idle or walking
    // A teleport arrival is a silhouette until its end event (Interaction_BaseTeleporter (:328, :378))
    // Starting the cutscene in that window leaves the silhouette stuck
    private static bool PlayerIsFree()
    {
        if (PlayerFarming.players == null || PlayerFarming.players.Count == 0)
        {
            return false;
        }

        foreach (var player in PlayerFarming.players)
        {
            var state = player == null ? null : player.state;
            if (state == null || state.LockStateChanges)
            {
                return false;
            }

            if (state.CURRENT_STATE != StateMachine.State.Idle
                && state.CURRENT_STATE != StateMachine.State.Moving)
            {
                return false;
            }
        }

        return true;
    }

    // Runs the upgrade, holds it until the base is ready, or blocks one that would lower the tier
    [HarmonyPatch(typeof(BiomeBaseManager), "UpgradeBase")]
    [HarmonyPrefix]
    private static bool UpgradeBase_Prefix(UpgradeSystem.Type upgradeType)
    {
        if (!StartsTheRoutine(upgradeType))
        {
            return true;
        }

        // The routine builds whatever tier it's given
        // Tiers can arrive out of order. A late Building_Temple2 would rebuild a tier IV base as II
        var requested = TierOf(upgradeType);
        var current = CurrentTier();

        if (current > 0 && requested <= current)
        {
            // Runs the highest tier owned instead, which also repairs a base that fell behind
            var highest = HighestOwnedTier();

            if (highest != null && TierOf(highest.Value) > current && BaseIsReady())
            {
                Log.LogWarning($"[AP] {upgradeType} would rebuild the base at tier {requested}, "
                    + $"below the tier {current} already standing. Running {highest} instead.");
                deferred = highest;
                loggedWaiting = false;
                return false;
            }

            Log.LogInfo($"[AP] Skipped {upgradeType}: the base is already at tier {current}. "
                + "Running it would downgrade the Temple and Shrine.");
            return false;
        }

        if (BaseIsReady())
        {
            return true;
        }

        deferred = upgradeType;
        loggedWaiting = false;
        Log.LogWarning($"[AP] Held back the {upgradeType} base upgrade: the base isn't live "
            + $"({BuildingShrine.Shrines?.Count ?? 0} shrine(s) active). Running it now would "
            + "deactivate your character and block menus with no way back. It will run as soon as "
            + "the base is ready.");
        return false;
    }

    // Called on disconnect. A held upgrade belongs to the save it was held on
    internal static void Reset()
    {
        deferred = null;
        loggedWaiting = false;
        repairAttempted = false;
    }

    // Runs the held upgrade once the base and player are ready, else checks for a repair
    internal static void Tick()
    {
        if (deferred == null)
        {
            RepairIfBehind();
            return;
        }

        if (!BaseIsReady() || !PlayerIsFree())
        {
            if (!loggedWaiting)
            {
                loggedWaiting = true;
                Log.LogDebug($"[AP] Still waiting to run the {deferred} base upgrade.");
            }
            return;
        }

        var upgrade = deferred.Value;

        // Cleared first: the routine calls UnlockAbility again for the paired Shrine tier
        deferred = null;
        loggedWaiting = false;

        // Held on another save that this one doesn't share
        if (!UpgradeSystem.GetUnlocked(upgrade))
        {
            Log.LogWarning($"[AP] Dropped the held-back {upgrade} base upgrade: this save hasn't unlocked it.");
            return;
        }

        var manager = BiomeBaseManager.Instance;
        if (manager == null || UpgradeBaseMethod == null)
        {
            Log.LogError($"[AP] Could not replay the {upgrade} base upgrade - no BiomeBaseManager. "
                + "The unlock is recorded, so the buildings catch up on the next load.");
            return;
        }

        Log.LogInfo($"[AP] Base is ready - running the held-back {upgrade} upgrade now.");
        UpgradeBaseMethod.Invoke(manager, new object[] { upgrade });
    }

    // Queues the highest tier owned if the base is built below it
    // The prefix only repairs when something calls UpgradeBase, which may never happen
    private static void RepairIfBehind()
    {
        if (repairAttempted || !BaseIsReady())
        {
            return;
        }

        var highest = HighestOwnedTier();
        if (highest == null)
        {
            return;
        }

        var current = CurrentTier();
        if (current <= 0 || TierOf(highest.Value) <= current)
        {
            return;
        }

        repairAttempted = true;
        Log.LogWarning($"[AP] The base is built at tier {current} but the save records "
            + $"{highest} as unlocked. Rebuilding to match - this happens once per session.");
        deferred = highest;
        loggedWaiting = false;
    }

    // Adds a finalizer to UpgradeBaseRoutine that gives control back if it throws
    // Patched by hand: MethodType.Enumerator would need its own nested class
    internal static void ApplyRoutineFinalizer(Harmony harmony)
    {
        try
        {
            var routine = AccessTools.Method(typeof(BiomeBaseManager), "UpgradeBaseRoutine");
            var moveNext = routine == null ? null : AccessTools.EnumeratorMoveNext(routine);

            if (moveNext == null)
            {
                Log.LogWarning("[AP] Couldn't find UpgradeBaseRoutine's state machine, so a base "
                    + "upgrade that throws will still lock the game. The guard above still covers "
                    + "the known cause.");
                return;
            }

            harmony.Patch(moveNext, finalizer: new HarmonyMethod(
                typeof(BaseUpgradeGuardPatch), nameof(RoutineFinalizer)));
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't guard UpgradeBaseRoutine against exceptions: {e.Message}");
        }
    }

    // Gives back the menus, players and camera the routine took, then swallows the exception
    // Rethrowing would just break the same coroutine again
    private static Exception RoutineFinalizer(Exception __exception)
    {
        if (__exception == null)
        {
            return null;
        }

        Log.LogError($"[AP] The base upgrade threw: {__exception.GetType().Name}: "
            + $"{__exception.Message}. Restoring control - the upgrade itself did not finish.");

        try
        {
            var ui = MonoSingleton<UIManager>.Instance;
            if (ui != null)
            {
                ui.ForceBlockMenus = false;
            }

            foreach (var player in PlayerFarming.players)
            {
                if (player?.gameObject == null)
                {
                    continue;
                }

                player.gameObject.SetActive(true);

                // The routine sets CustomAnimation (BiomeBaseManager (:991)) before the Temple lookup
                // Without this the player can't move
                if (player.state != null)
                {
                    player.state.CURRENT_STATE = StateMachine.State.Idle;
                }

                if (player.indicator != null)
                {
                    player.indicator.SetGameObjectActive(true);
                }
            }

            // The routine pins the camera to the shrine (:938) and never unpins it on failure
            var camera = GameManager.GetInstance()?.CamFollowTarget;
            if (camera != null)
            {
                foreach (var shrine in BuildingShrine.Shrines)
                {
                    if (shrine != null)
                    {
                        camera.RemoveTarget(shrine.gameObject);
                    }
                }
            }
        }
        catch (Exception e)
        {
            Log.LogError($"[AP] Recovery itself failed: {e.Message}. A reload is the way out.");
        }

        return null;
    }
}
