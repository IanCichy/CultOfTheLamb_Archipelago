using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Console;

// Debug keys as BepInEx keybinds. A normal build has only F9, the state dump.
// Every other key, and Console/Dev, builds only with AP_DEBUG_KEYS.
// Several write real save state or send checks.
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
        // In every build. Bug reports are "press F9, send LogOutput.log".
        debugKey = Bind(config, "DumpStateKey", KeyCode.F9,
            "Dumps Archipelago client state, the game's boss-kill records, and every "
            + "MiniBossController in the current scene (internal name -> display name) to the log.");

#if AP_DEBUG_KEYS
        // Original config name. Keeps existing bindings.
        connectKey = Bind(config, "ConnectKey", KeyCode.F5,
            "Opens (or closes) the Archipelago connection panel.");

        // KeyboardShortcut needs unlisted modifiers released. Plain F9 doesn't fire on Ctrl+F9.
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

        BindFeatureKey(config, "DiscoverHubsKey", KeyCode.F8,
            "Puts every hub on the world map (Pilgrim's Passage, Spore Grotto, Smuggler's "
            + "Sanctuary, Midas's Cave, Ratau's home) so their shops and card sources can be "
            + "tested without walking there first. Skips the hub reveal rooms: throwaway saves only.",
            DebugActions.DiscoverHubs,
            KeyCode.LeftControl);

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

    // Handlers call game APIs that may not be ready yet (main menu, mid-crusade).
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

    // Events, not BindFeatureKey handlers: they need the plugin's client.
    internal static event Action OnQuestGuideKeyPressed;

    internal static event Action OnCompleteBishopsKeyPressed;

    internal static event Action OnDeathLinkKeyPressed;
#endif
}
