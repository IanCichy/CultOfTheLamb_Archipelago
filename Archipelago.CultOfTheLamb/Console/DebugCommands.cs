using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Console;

// Debug keys as BepInEx keybinds, since the game has no dev console. A normal build has only F9,
// the state dump. Every other key, and Console/Dev behind it, builds only with AP_DEBUG_KEYS,
// because several write real state or reach the server and would corrupt a shared multiworld.
internal static class DebugCommands
{
    private static readonly List<(ConfigEntry<KeyboardShortcut> Key, Action Handler)> bindings = new();

    private static ConfigEntry<KeyboardShortcut> debugKey;

#if AP_DEBUG_KEYS
    private static ConfigEntry<KeyboardShortcut> connectKey;
    private static ConfigEntry<KeyboardShortcut> questGuideKey;
    private static ConfigEntry<KeyboardShortcut> completeBishopsKey;
    private static ConfigEntry<KeyboardShortcut> deathLinkKey;
#endif

    internal static void Init(ConfigFile config)
    {
        // ---- the only key in a normal build ----

        // The whole bug-reporting flow is "press F9, send LogOutput.log", so this has to survive
        // in every build or bug reports lose their main diagnostic.
        debugKey = Bind(config, "DumpStateKey", KeyCode.F9,
            "Dumps Archipelago client state, the game's boss-kill records, and every "
            + "MiniBossController in the current scene (internal name -> display name) to the log.");

#if AP_DEBUG_KEYS
        // ---- developer only, compiled out of every other build ----

        // A shortcut, not the only way in. The panel is on the main menu and the pause menu, so
        // players never need this. Kept on its original config name so existing setups don't lose
        // their binding.
        connectKey = Bind(config, "ConnectKey", KeyCode.F5,
            "Opens (or closes) the Archipelago connection panel.");

        // BepInEx's KeyboardShortcut requires unlisted modifiers to be up, so this doesn't also
        // fire the plain-F9 dump above.
        questGuideKey = Bind(config, "DumpQuestGuideKey", KeyCode.F9,
            "Dumps the Archipelago objective guide - each line's I2 term, intended text and "
            + "read-back, plus every Archipelago objective sitting in the save - then sweeps "
            + "and rebuilds it.",
            KeyCode.LeftControl);

        completeBishopsKey = Bind(config, "CompleteBishopsKey", KeyCode.F2,
            "Records all four Bishops as beaten, breaks every chain on the Gateway door and lifts "
            + "the Follower requirement on the crusade and ritual doors until restart, so the "
            + "Narinder goal can be tested without a full playthrough. Refuses on any other "
            + "goal, where it would just be a way to win instantly.",
            KeyCode.LeftControl);

        BindFeatureKey(config, "GodModeKey", KeyCode.F1,
            "Toggles developer god mode: the player takes no damage and deals 5x damage. "
            + "Runtime only, never written to the save.",
            GodMode.Toggle,
            KeyCode.LeftControl);

        BindFeatureKey(config, "ListSermonUpgradesKey", KeyCode.F2,
            "Lists the sermon upgrades you own to the log. Does NOT open the game's upgrade "
            + "tree - that menu can't be dismissed without picking an upgrade, which would "
            + "hand out one the randomizer never granted.",
            DebugActions.ListOwnedSermonUpgrades);

        BindFeatureKey(config, "FillSermonBarKey", KeyCode.F3,
            "Fills the sermon XP bar so the next sermon at the Temple immediately pays out "
            + "(tests sermon checks without grinding real sermons).",
            DebugActions.FillSermonBar);

        // A shortcut, not the only way in. The viewer is on the Temple Altar menu. Useful because
        // this reaches it from anywhere, including away from the Temple.
        BindFeatureKey(config, "SermonTreeViewerKey", KeyCode.F3,
            "Opens the game's own sermon upgrade tree as a read-only viewer.",
            () => UI.SermonTreeViewer.Open(null),
            KeyCode.LeftControl);

        BindFeatureKey(config, "FinishTutorialKey", KeyCode.F4,
            "Sets the tutorial flags a Quick Start save begins with, so a save started without "
            + "Quick Start stops blocking building, faith and the base door. Skips the parts of "
            + "SetTutorialVariables that would reset health, game time or the save id.",
            DebugActions.FinishTutorial,
            KeyCode.LeftControl);

        BindFeatureKey(config, "GiveResourcesKey", KeyCode.F6,
            "Grants a few resource items (tests filler-item grants).",
            DebugActions.GiveResources);

        BindFeatureKey(config, "UnlockSermonKey", KeyCode.F7,
            "Unlocks one sermon/ability upgrade (tests sermon-upgrade item grants).",
            DebugActions.UnlockSampleSermon);

        BindFeatureKey(config, "UnlockTarotKey", KeyCode.F8,
            "Unlocks one tarot card (tests tarot item grants).",
            DebugActions.UnlockSampleTarot);

        BindFeatureKey(config, "UnlockFleeceKey", KeyCode.F10,
            "Unlocks one fleece (tests fleece item grants).",
            DebugActions.UnlockSampleFleece);

        deathLinkKey = Bind(config, "DeathLinkKey", KeyCode.F11,
            "Applies a Death Link as if another player had died, through the same path a real "
            + "one takes. Does nothing unless this seed has Death Link on.",
            KeyCode.LeftControl);

        Log.LogWarning("[AP] Developer debug keys are compiled into this build. Do not hand it "
            + "to anyone - several of these write save state and send real checks.");
#endif
    }

    private static ConfigEntry<KeyboardShortcut> Bind(
        ConfigFile config, string name, KeyCode key, string description, params KeyCode[] modifiers) =>
        config.Bind("Debug", name, new KeyboardShortcut(key, modifiers), description);

#if AP_DEBUG_KEYS
    private static void BindFeatureKey(
        ConfigFile config, string name, KeyCode key, string description, Action handler,
        params KeyCode[] modifiers)
    {
        bindings.Add((Bind(config, name, key, description, modifiers), handler));
    }
#endif

    internal static void Update()
    {
        // The event-based keys need the plugin's Archipelago reference, which isn't available
        // when bindings is built, so they can't live in that list.
        Fire(debugKey, () => OnDebugKeyPressed?.Invoke());

#if AP_DEBUG_KEYS
        Fire(connectKey, () => OnConnectKeyPressed?.Invoke());
        Fire(questGuideKey, () => OnQuestGuideKeyPressed?.Invoke());
        Fire(completeBishopsKey, () => OnCompleteBishopsKeyPressed?.Invoke());
        Fire(deathLinkKey, () => OnDeathLinkKeyPressed?.Invoke());
#endif

        foreach (var (key, handler) in bindings)
        {
            Fire(key, handler);
        }
    }

    // Runs a keybind's handler if it was pressed.
    //
    // A debug keybind must never take the game down with it. These call into game APIs that
    // may not be initialized depending on where the player is, such as the main menu or
    // mid-crusade
    private static void Fire(ConfigEntry<KeyboardShortcut> key, Action handler)
    {
        if (key == null || !key.Value.IsDown())
        {
            return;
        }

        try
        {
            handler();
        }
        catch (Exception e)
        {
            Log.LogError($"[AP] Debug key '{key.Definition.Key}' threw: {e}");
        }
    }

    internal static event Action OnDebugKeyPressed;

#if AP_DEBUG_KEYS
    internal static event Action OnConnectKeyPressed;

    // Ctrl+F9. An event rather than a BindFeatureKey handler, because it needs the
    // ArchipelagoClient, which lives on the plugin
    internal static event Action OnQuestGuideKeyPressed;

    // Ctrl+F2. Needs the ArchipelagoClient to re-check the goal after writing
    internal static event Action OnCompleteBishopsKeyPressed;

    internal static event Action OnDeathLinkKeyPressed;
#endif
}
