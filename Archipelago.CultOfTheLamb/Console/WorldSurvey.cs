#if AP_DEBUG_KEYS
using System;
using System.Collections.Generic;
using UnityEngine.SceneManagement;

namespace Archipelago.CultOfTheLamb.Console;

// Debug only. Logs what the game hands out and asks for as you play, one "[AP] Survey:" line per
// event, so a play-through of new content (Woolhaven) becomes a list of candidate checks and the
// conditions behind them. Game events only, no patches, so it can't change what it watches.
internal static class WorldSurvey
{
    private static bool registered;

    // First gain of each item per session. Every pickup would bury the rest of the log.
    private static readonly HashSet<InventoryItem.ITEM_TYPE> seenItems = new();

    internal static void Register()
    {
        if (registered)
        {
            return;
        }

        registered = true;

        SceneManager.sceneLoaded += (scene, _) =>
            Survey($"scene {scene.name} (location {PlayerFarming.Location})");

        ObjectiveManager.OnObjectiveAdded += o => Survey($"objective added {Describe(o)}");
        ObjectiveManager.OnObjectiveCompleted += o => Survey($"objective done {Describe(o)}");
        ObjectiveManager.OnObjectiveFailed += o => Survey($"objective failed {Describe(o)}");
        ObjectiveManager.OnObjectiveGroupCompleted += g => Survey($"objective group done {g}");

        UpgradeSystem.OnAbilityUnlocked += u => Survey($"upgrade {u}");
        DoctrineUpgradeSystem.OnDoctrineUnlocked += d => Survey($"doctrine {d}");
        DataManager.OnSkinUnlocked += s => Survey($"form {s}");
        DataManager.OnWeaponUnlocked += w => Survey($"weapon {w}");
        DataManager.OnCurseUnlocked += c => Survey($"curse {c}");

        StructureManager.OnStructureAdded += s => Survey($"structure placed {s?.Type}");
        FollowerManager.OnFollowerAdded += id => Survey($"follower added #{id}");

        Inventory.OnItemAddedToInventory += (type, delta) =>
        {
            if (delta > 0 && seenItems.Add(type))
            {
                Survey($"first {type} (+{delta})");
            }
        };

        Log.LogInfo("[AP] Survey: logging game events (debug build).");
    }

    // The Woolhaven state that F9 can't otherwise show
    internal static void DumpWoolhaven()
    {
        var d = DataManager.Instance;
        if (d == null)
        {
            return;
        }

        var mutated = 0;
        foreach (var follower in d.Followers)
        {
            if (follower != null && follower.Traits.Contains(FollowerTrait.TraitType.Mutated))
            {
                mutated++;
            }
        }

        Log.LogInfo($"[AP] Survey: Woolhaven | winterSystem={UpgradeSystem.GetUnlocked(UpgradeSystem.Type.WinterSystem)} | winterMode={d.WinterModeActive} | offering={d.YngyaOffering} | rotOfferings={d.YngyaRotOfferingsReceived} | dlcTreeTier={d.DLCCurrentUpgradeTreeTier} | snowIncrement={d.DLCUpgradeTreeSnowIncrement} | furnaceTech={UpgradeSystem.GetUnlocked(UpgradeSystem.Type.Building_Furnace)} | builtFurnace={d.BuiltFurnace} | land={d.LandPurchased} | season={SeasonsManager.CurrentSeason} | winterSeverity={SeasonsManager.WinterSeverity} | mutatedFollowers={mutated} | location={d.CurrentLocation}");
    }

    private static string Describe(ObjectivesData o)
    {
        if (o == null)
        {
            return "(none)";
        }

        string text;
        try
        {
            text = o.Text;
        }
        catch (Exception)
        {
            text = "?";
        }

        return $"[{o.GroupId}] {o.Type}: {text}";
    }

    private static void Survey(string message)
    {
        try
        {
            Log.LogInfo($"[AP] Survey: {message}");
        }
        catch (Exception)
        {
            // Never let logging break a game event
        }
    }
}
#endif
