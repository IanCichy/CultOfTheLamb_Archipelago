using System;
using System.Collections.Generic;
using System.Linq;

namespace Archipelago.CultOfTheLamb.Services;

// Grants the decorations and follower forms a seed set to unlock_all, read from the game's own
// tables so new updates are covered. Each runs once per save as soon as it loads. Nothing is
// taken back on disconnect: revoking a form someone has used for hours is worse than leaving it.
internal class CosmeticUnlockService : IService
{
    private readonly List<UpgradeSystem.Type> decorationUpgrades;
    private readonly bool unlockAllDecorations;
    private readonly bool unlockForms;

    // What checks_plus_free leaves alone: the pools and sets that carry checks, since granting
    // them would send every check at once, and the forms that are items in the pool.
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
        // Deliberately empty. See the class comment.
    }

    // Retried each tick until a save is loaded, since slot data can arrive before the save
    // finishes loading.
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

    // Two passes, because the game gates decorations two different ways and the techs reach only
    // fifteen of the two hundred-odd types. See GrantIndividualDecorations.
    private void GrantDecorations()
    {
        var granted = 0;
        foreach (var upgrade in decorationUpgrades)
        {
            if (UpgradeSystem.UnlockAbility(upgrade))
            {
                granted++;
            }

            // Claimed either way, so the game doesn't queue a reveal popup for something the
            // player never chose. The free Divine Inspiration set is handled the same way.
            UpgradeReveal.Claim(upgrade);
        }

        Log.LogInfo($"[AP] Decorations: {granted} tech(s) unlocked ({decorationUpgrades.Count - granted} already held).");

        if (unlockAllDecorations)
        {
            GrantIndividualDecorations();
        }
    }

    // The decorations the two Divine Inspiration techs don't cover, written straight into
    // UnlockedStructures because CompleteResearch would queue a popup per decoration. Filtered
    // like the game's GetAvailableDecorations, so trophies, event sets and Mystic Shop stock stay earned.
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

    // The four paid packs are skipped because the game adds their structures itself on
    // activation. Woolhaven's are skipped because they are earned there: ActivateMajorDLC
    // unlocks nothing.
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

            // Hidden forms stay out of the menu until unlocked, and invariant ones are never
            // listed. Some have no face art, so only the hidden Twitch and event forms go out.
            if (character.Invariant || (character.Hidden && !drops.Contains(skin)))
            {
                unfinished++;
                continue;
            }

            // One at a time, so a form that throws on unlock can't end the pass and leave every
            // later form locked. SetFollowerSkinUnlocked strips digits from most names first.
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

    // Woolhaven entries that are characters rather than follower forms. The bosses, the cult
    // leaders, the Lamb and the snowmen are caught by name further down, so this is only the
    // named NPCs left over. Everything else in MajorDLCSkins goes to an owner.
    private static readonly string[] MajorDlcNonForms =
    {
        "Midas", "Orca", "IceGore", "Mole", "Yngya", "ChosenChild", "Executioner",
    };

    // Forms never handed out. The paid packs and pre-order form are unlocked by the game itself
    // on purchase. OnBlackList isn't used: it holds ordinary forms like Axolotl and Crab, so only
    // its "Boss" rule is kept.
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

        // The four cosmetic packs, which name their own skins. No ownership check needed:
        // ActivateCultistDLC and its siblings unlock a pack's skins the moment the game sees
        // you own it, so an owner already holds these and a non-owner must never be given them.
        AddAll(DataManager.CultistDLCSkins);
        AddAll(DataManager.HereticDLCSkins);
        AddAll(DataManager.SinfulDLCSkins);
        AddAll(DataManager.PilgrimDLCSkins);

        // The pre-order bonus, granted only by ActivatePrePurchaseDLC (DataManager.cs:4059) and
        // in none of the pack lists.
        skip.Add("Cthulhu");

        // Woolhaven forms are earned in play (ActivateMajorDLC unlocks nothing), so an owner gets
        // them here. Steam is asked directly because the save's MAJOR_DLC flag settles about a
        // second into the session.
        if (GameManager.AuthenticateMajorDLC())
        {
            // Named rather than blacklist-filtered, since the blacklist also holds real Woolhaven
            // forms (the Rot bugs and dragons, Chameleon, Wombat, SnowLeopard).
            AddAll(MajorDlcNonForms);
        }
        else
        {
            AddAll(data.MajorDLCSkins);
        }

        // Bosses, the four cult leaders and their Healed variants, the Woolhaven snowman quest
        // and the Lamb. None are follower forms, and they show as blank heads in Choose Form.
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

    // Twitch drops and event forms. The game marks them hidden, but they have full art and are
    // the hardest to get otherwise. Paid ones in these lists are already in the skip set.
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
