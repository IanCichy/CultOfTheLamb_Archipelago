using System;
using System.Reflection;
using HarmonyLib;
using Lamb.UI;

namespace Archipelago.CultOfTheLamb.Patches;

// UpgradeBaseRoutine blocks menus and deactivates every player (BiomeBaseManager.cs:915-918) before
// it checks anything, so a throw for want of a Shrine strands the player. Granted upgrades drain
// at the next reveal, which can be off-base (RelicsUnlockRoom.cs:94, RatauHomeShop.cs:55), so the
// upgrade is delayed until the base is live rather than skipped.
[HarmonyPatch]
internal static class BaseUpgradeGuardPatch
{
    // Only one slot, and UnlockAbility does no prerequisite check, so a second upgrade overwrites
    // this. The downgrade branch and RepairIfBehind cover that case.
    private static UpgradeSystem.Type? deferred;

    private static bool loggedWaiting;

    private static bool repairAttempted;

    private static readonly MethodInfo UpgradeBaseMethod =
        AccessTools.Method(typeof(BiomeBaseManager), "UpgradeBase");

    // BiomeBaseManager.cs:904-910
    private static bool StartsTheRoutine(UpgradeSystem.Type type) =>
        TierOf(type) > 0;

    private static int TierOf(UpgradeSystem.Type type) => type switch
    {
        UpgradeSystem.Type.Building_Temple2 => 2,
        UpgradeSystem.Type.Temple_III => 3,
        UpgradeSystem.Type.Temple_IV => 4,
        _ => 0,
    };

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

    // Nullable because UpgradeSystem.Type has no None member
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

    // The routine indexes Shrine and Temple unguarded (BiomeBaseManager.cs:920 and :994), and a new
    // save has a Shrine but no Temple. Menus are checked since the camera sequence should not
    // start under an open menu.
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

    // The teleporter holds an arriving player in a black silhouette
    // (Interaction_BaseTeleporter.cs:328-329) cleared by its warp-in-burst_end event (:378-385).
    // Starting the upgrade in that window swallows the event and the silhouette sticks.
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

    [HarmonyPatch(typeof(BiomeBaseManager), "UpgradeBase")]
    [HarmonyPrefix]
    private static bool UpgradeBase_Prefix(UpgradeSystem.Type upgradeType)
    {
        if (!StartsTheRoutine(upgradeType))
        {
            return true;
        }

        // The routine places whatever tier it is handed, so a tier at or below the current one
        // downgrades the base. Multiworld tiers can arrive out of order and wait in
        // UnlocksToReveal, so a queued Building_Temple2 could rebuild a tier IV base as II.
        var requested = TierOf(upgradeType);
        var current = CurrentTier();

        if (current > 0 && requested <= current)
        {
            // Re-runs the highest tier owned instead of refusing, which repairs structures that
            // fell behind the record.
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

    // The upgrade is a multi-second animation, so the once-a-second tick is often enough
    internal static void Tick()
    {
        if (deferred == null)
        {
            RepairIfBehind();
            return;
        }

        // This starts the cutscene on its own timing, which can land mid-arrival at the base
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

        // Cleared before the call because the routine re-enters UnlockAbility for the paired
        // Shrine tier.
        deferred = null;
        loggedWaiting = false;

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

    // Needed because the prefix's repair branch only runs when something calls UpgradeBase, and
    // nothing in UnlocksToReveal may be left to. Once per session, since a repair that doesn't
    // take would re-fire the cutscene every tick.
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

    // Patched by hand against the iterator's MoveNext, since MethodType.Enumerator would need its
    // own nested class next to this one's method-level targets.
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

    // Gives back the menus and players the routine took, then swallows the exception, since
    // rethrowing just breaks the same coroutine again.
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

                // :991 sets CustomAnimation right before the Temple lookup at :994, so
                // reactivation alone leaves the player unable to move.
                if (player.state != null)
                {
                    player.state.CURRENT_STATE = StateMachine.State.Idle;
                }

                if (player.indicator != null)
                {
                    player.indicator.SetGameObjectActive(true);
                }
            }

            // :938 pins the camera to the shrine, and the failure path never undoes it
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
