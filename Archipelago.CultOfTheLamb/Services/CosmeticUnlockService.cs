using System;
using System.Collections.Generic;
using System.Linq;

namespace Archipelago.CultOfTheLamb.Services;

// Grants what a seed set to unlock_all, read from the game's own tables so new updates are
// covered. Nothing is revoked on disconnect, since taking back a form in use is worse.
internal class CosmeticUnlockService : IService
{
    private readonly List<UpgradeSystem.Type> decorationUpgrades;
    private readonly bool unlockAllDecorations;
    private readonly bool unlockForms;

    // checks_plus_free leaves alone the pools and sets that carry checks, since granting them
    // would send every check at once, and the forms that are items in the pool.
    private readonly HashSet<WorshipperData.DropLocation> checkFormPools;
    private readonly HashSet<string> pooledForms;
    private readonly HashSet<DataManager.DecorationType> checkDecorationSets;

    private bool decorationsDone;
    private bool formsDone;
    private bool loggedWaitingForSave;

    internal CosmeticUnlockService(
        List<UpgradeSystem.Type> decorationUpgrades,
        bool unlockAllDecorations,
        bool unlockForms,
        HashSet<WorshipperData.DropLocation> checkFormPools,
        HashSet<string> pooledForms,
        HashSet<DataManager.DecorationType> checkDecorationSets)
    {
        this.decorationUpgrades = decorationUpgrades ?? new List<UpgradeSystem.Type>();
        this.unlockAllDecorations = unlockAllDecorations;
        this.unlockForms = unlockForms;
        this.checkFormPools = checkFormPools ?? new HashSet<WorshipperData.DropLocation>();
        this.pooledForms = pooledForms ?? new HashSet<string>();
        this.checkDecorationSets = checkDecorationSets ?? new HashSet<DataManager.DecorationType>();
    }

    internal bool HasWork =>
        decorationUpgrades.Count > 0 || unlockAllDecorations || unlockForms;

    public void Register()
    {
        decorationsDone = decorationUpgrades.Count == 0 && !unlockAllDecorations;
        formsDone = !unlockForms;
        loggedWaitingForSave = false;
    }

    public void Unregister()
    {
        // Deliberately empty, since nothing is revoked on disconnect.
    }

    // Retried each tick, since slot data can arrive before the save finishes loading.
    internal void Tick()
    {
        if (decorationsDone && formsDone)
        {
            return;
        }

        if (!SaveSlot.IsLoaded)
        {
            if (!loggedWaitingForSave)
            {
                loggedWaitingForSave = true;
                Log.LogInfo("[AP] Cosmetic unlocks are waiting for a save to load.");
            }

            return;
        }

        if (!decorationsDone)
        {
            decorationsDone = true;
            try
            {
                GrantDecorations();
            }
            catch (Exception e)
            {
                Log.LogWarning($"[AP] Couldn't unlock the decorations, so they stay gated the way the game gates them: {e}");
            }
        }

        if (!formsDone)
        {
            formsDone = true;
            try
            {
                GrantFollowerForms();
            }
            catch (Exception e)
            {
                Log.LogWarning($"[AP] Couldn't unlock the follower forms, so they stay gated the way the game gates them: {e}");
            }
        }
    }

    // Two passes, since the techs reach only fifteen of the two hundred-odd decoration types.
    private void GrantDecorations()
    {
        var granted = 0;
        foreach (var upgrade in decorationUpgrades)
        {
            if (UpgradeSystem.UnlockAbility(upgrade))
            {
                granted++;
            }

            // Claimed either way, so the game doesn't queue a reveal popup the player never chose.
            UpgradeReveal.Claim(upgrade);
        }

        Log.LogInfo($"[AP] Decorations: {granted} tech(s) unlocked ({decorationUpgrades.Count - granted} already held).");

        if (unlockAllDecorations)
        {
            GrantIndividualDecorations();
        }
    }

    // Written straight into UnlockedStructures because CompleteResearch would queue a popup each.
    // Filtered like GetAvailableDecorations, so trophies, event sets and Mystic Shop stock stay
    // earned.
    private void GrantIndividualDecorations()
    {
        var skipped = BuildDecorationSkipSet();
        var granted = 0;

        foreach (var type in StructuresData.AllStructures)
        {
            if (StructuresData.GetCategory(type) != StructureBrain.Categories.AESTHETIC)
            {
                continue;
            }

            if (skipped.Contains(type) || DataManager.OnDecorationBlacklist(type)
                || checkDecorationSets.Contains(DataManager.GetDecorationType(type)))
            {
                continue;
            }

            if (StructuresData.GetUnlocked(type))
            {
                continue;
            }

            DataManager.Instance.UnlockedStructures.Add(type);

            // Marked seen too, or every one of these carries a "new" badge in the build menu.
            StructuresData.SetRevealed(type);
            granted++;
        }

        Log.LogInfo($"[AP] Decorations: {granted} individual decoration(s) unlocked.");
    }

    // The paid packs add their own structures on activation. Woolhaven's are earned there, since
    // ActivateMajorDLC unlocks nothing.
    private static HashSet<StructureBrain.TYPES> BuildDecorationSkipSet()
    {
        var skip = new HashSet<StructureBrain.TYPES>();

        void AddAll(IEnumerable<StructureBrain.TYPES> types)
        {
            if (types == null)
            {
                return;
            }

            foreach (var type in types)
            {
                skip.Add(type);
            }
        }

        AddAll(DataManager.CultistDLCStructures);
        AddAll(DataManager.HereticDLCStructures);
        AddAll(DataManager.SinfulDLCStructures);
        AddAll(DataManager.PilgrimDLCStructures);
        AddAll(DataManager.MajorDLCStructures);

        // The plush bonus, a paid extra outside the pack lists (ActivatePlushBonusDLC)
        skip.Add(StructureBrain.TYPES.DECORATION_PLUSH);

        return skip;
    }

    private void GrantFollowerForms()
    {
        if (WorshipperData.Instance == null || DataManager.Instance == null)
        {
            Log.LogWarning("[AP] No worshipper data yet, so follower forms stay as they are.");
            return;
        }

        var skipped = BuildSkipSet();
        var drops = BuildTwitchAndEventSet();
        var granted = 0;
        var failed = 0;
        var unfinished = 0;

        foreach (var character in WorshipperData.Instance.Characters)
        {
            if (character?.Skin == null || character.Skin.Count == 0)
            {
                continue;
            }

            var skin = character.Skin[0].Skin;
            if (string.IsNullOrEmpty(skin) || skipped.Contains(skin)
                || checkFormPools.Contains(character.DropLocation) || pooledForms.Contains(skin))
            {
                continue;
            }

            if (DataManager.GetFollowerSkinUnlocked(skin))
            {
                continue;
            }

            // Some hidden forms have no face art, so only the hidden Twitch and event forms go out.
            if (character.Invariant || (character.Hidden && !drops.Contains(skin)))
            {
                unfinished++;
                continue;
            }

            // One at a time, so a form that throws can't leave every later form locked.
            try
            {
                DataManager.SetFollowerSkinUnlocked(skin);
                granted++;
            }
            catch (Exception e)
            {
                failed++;
                Log.LogWarning($"[AP] Follower form '{skin}' wouldn't unlock, so it stays as the game has it: {e.Message}");
            }
        }

        Log.LogInfo($"[AP] Follower forms: {granted} unlocked, {skipped.Count} left alone as boss or DLC forms, {unfinished} hidden or unfinished{(failed > 0 ? $", {failed} failed" : string.Empty)}.");
    }

    // Woolhaven NPCs that aren't follower forms and aren't caught by the name checks below.
    private static readonly string[] MajorDlcNonForms =
    {
        "Midas", "Orca", "IceGore", "Mole", "Yngya", "ChosenChild", "Executioner",
    };

    // Paid packs and the pre-order form are unlocked by the game on purchase. OnBlackList holds
    // ordinary forms like Axolotl and Crab, so only its "Boss" rule is kept.
    private static HashSet<string> BuildSkipSet()
    {
        var data = DataManager.Instance;
        var skip = new HashSet<string>();

        void AddAll(IEnumerable<string> names)
        {
            if (names == null)
            {
                return;
            }

            foreach (var name in names)
            {
                if (!string.IsNullOrEmpty(name))
                {
                    skip.Add(name);
                }
            }
        }

        // ActivateCultistDLC and its siblings unlock a pack's skins once the game sees you own it,
        // so an owner already has these and a non-owner must never get them.
        AddAll(DataManager.CultistDLCSkins);
        AddAll(DataManager.HereticDLCSkins);
        AddAll(DataManager.SinfulDLCSkins);
        AddAll(DataManager.PilgrimDLCSkins);

        // Pre-order bonus, granted only by ActivatePrePurchaseDLC (DataManager.cs:4059).
        skip.Add("Cthulhu");

        // Woolhaven forms are earned in play. Steam is asked directly because the save's
        // MAJOR_DLC flag settles about a second into the session.
        if (GameManager.AuthenticateMajorDLC())
        {
            // Named, since the blacklist also holds real Woolhaven forms like the Rot bugs.
            AddAll(MajorDlcNonForms);
        }
        else
        {
            AddAll(data.MajorDLCSkins);
        }

        // Bosses, cult leaders, snowmen and the Lamb show as blank heads in Choose Form.
        foreach (var character in WorshipperData.Instance.Characters)
        {
            var skin = character?.Skin != null && character.Skin.Count > 0
                ? character.Skin[0].Skin
                : null;

            if (skin != null
                && (skin.Contains("Boss")
                    || skin.Contains("CultLeader")
                    || skin.Contains("Snowman")
                    || skin == "Lamb"))
            {
                skip.Add(skin);
            }
        }

        // Owning the Snail form stops snails spawning (GenerateRoom.cs:1903), and they are the only
        // source of Shells, so granting it would strand every Snail Shrine. The shrines award it.
        skip.Add("Snail");

        return skip;
    }

    // Twitch drops and event forms. Hidden by the game, but they have full art.
    private static HashSet<string> BuildTwitchAndEventSet()
    {
        var data = DataManager.Instance;
        var drops = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in (data.DLCSkins ?? new List<string>())
                     .Concat(data.SpecialEventSkins ?? new string[0]))
        {
            if (!string.IsNullOrEmpty(name))
            {
                drops.Add(name);
            }
        }

        return drops;
    }
}
