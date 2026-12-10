using Archipelago.CultOfTheLamb.Console;
using Archipelago.CultOfTheLamb.Patches;
using Archipelago.CultOfTheLamb.Services;
using Archipelago.CultOfTheLamb.UI;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Archipelago.CultOfTheLamb;

// BepInEx entry point and the mod's main Update loop.
// Runs the per-frame and once-a-second work on the main thread, in a fixed order.
[BepInPlugin(PluginGUID, PluginName, PluginVersion)]
public class ArchipelagoPlugin : BaseUnityPlugin
{
    public const string PluginGUID = "io.github.iancichy.archipelago-cultofthelamb";
    public const string PluginName = "Archipelago.CultOfTheLamb";
    // Keep in step with manifest.json, the csproj VersionPrefix, and MOD_VERSION in
    // worlds/cult_of_the_lamb/__init__.py
    public const string PluginVersion = "0.10.1";

    internal static ArchipelagoPlugin Instance { get; private set; }

    public static ConfigEntry<string> SlotNameEntry { get; set; }
    public static ConfigEntry<string> ServerNameEntry { get; set; }
    public static ConfigEntry<int> PortEntry { get; set; }
    public static ConfigEntry<string> PasswordEntry { get; set; }

    private ArchipelagoClient AP;

    // Lets patches check for a live session.
    // Connect and disconnect go through ArchipelagoConsoleCommand.
    internal ArchipelagoClient Client => AP;

    private ArchipelagoConnectPanel connectPanel;
    private Harmony harmony;
    private bool isReconnecting;

    public void Awake()
    {
        Log.Init(Logger);

        // Before anything that can fail. Patches read Instance?.Client even if startup dies part-way.
        Instance = this;

        try
        {
            harmony = new Harmony(PluginGUID);

            CreateConfigurations();

            AP = new ArchipelagoClient();

            connectPanel = new ArchipelagoConnectPanel(
                AP, ServerNameEntry, PortEntry, SlotNameEntry, PasswordEntry);
            connectPanel.AttachTo(gameObject.AddComponent<ApPanelHost>());

            ArchipelagoHudIndicator.IsConnected = () => AP.IsConnected;

            // Toggle, not Open: a second click closes a panel that opened and never drew.
            MenuButtonPatch.OnArchipelagoButtonPressed += () => connectPanel.Toggle();
            AP.OnClientDisconnect += AP_OnClientDisconnect;
            ArchipelagoConsoleCommand.OnArchipelagoCommandCalled += ArchipelagoConsoleCommand_OnArchipelagoCommandCalled;
            ArchipelagoConsoleCommand.OnArchipelagoDisconnectCommandCalled += () => AP.Disconnect();

            // Patches last. The pause-menu button needs its panel to exist first.
            ApplyPatches();
        }
        catch (System.Exception e)
        {
            Log.LogError($"{PluginName} v{PluginVersion} FAILED to start, so nothing is randomized "
                + $"and no checks will be sent this session: {e}");
            return;
        }

        // Separable features from here down. A failure turns off only that feature.
        TryStep("the save slot cleanup", Services.SaveSlotCleanup.Register);

        TryStep("the debug keys", () => DebugCommands.Init(Config));
#if AP_DEBUG_KEYS
        TryStep("the world survey", WorldSurvey.Register);
#endif

        // Patched by hand: the target is a compiler-generated iterator's MoveNext.
        TryStep("the base upgrade guard",
            () => BaseUpgradeGuardPatch.ApplyRoutineFinalizer(harmony));

        // Also by hand: the target lives inside a coroutine.
        TryStep("the boss chest fallback",
            () => OnboardingCompatibilityPatches.BossChestFragments.Apply(harmony));

        DebugCommands.OnDebugKeyPressed += () => DebugActions.DumpState(AP);
#if AP_DEBUG_KEYS
        DebugCommands.OnConnectKeyPressed += () => connectPanel.Toggle();
        DebugCommands.OnQuestGuideKeyPressed += () => DebugActions.DumpQuestGuide(AP);
        DebugCommands.OnCompleteBishopsKeyPressed += () => DebugActions.CompleteBishopsAndOpenGateway(AP);
        DebugCommands.OnDeathLinkKeyPressed += () => DebugActions.SimulateDeathLink(AP);
#endif

        Log.LogInfo($"{PluginName} v{PluginVersion} loaded.");
    }

    private static void TryStep(string what, System.Action step)
    {
        try
        {
            step();
        }
        catch (System.Exception e)
        {
            Log.LogWarning($"[AP] Could not set up {what}, so it is off for this session: {e}");
        }
    }

    // Per class, not PatchAll. PatchAll stops at the first target that doesn't resolve.
    // GameLibs are pinned. A target can be missing from the installed game.
    // Patches that should fail independently belong in separate classes.
    private void ApplyPatches()
    {
        System.Type[] types;
        try
        {
            types = AccessTools.GetTypesFromAssembly(
                System.Reflection.Assembly.GetExecutingAssembly());
        }
        catch (System.Exception e)
        {
            Log.LogError($"[AP] Could not list this assembly's patch classes, so none of the "
                + $"patches are installed this session: {e}");
            return;
        }

        foreach (var type in types)
        {
            try
            {
                harmony.CreateClassProcessor(type).Patch();
            }
            catch (System.Exception e)
            {
                Log.LogWarning($"[AP] Patch class {type.FullName} did not apply, so whatever it "
                    + $"adds is off for this session: {e.Message}");
            }
        }
    }

    public void Update()
    {
        DebugCommands.Update();

        // The panels' escape keys.
        // Not on the OnGUI host: a host that stopped running is one thing this catches.
        ApPanelBase.TickAll();

#if AP_DEBUG_KEYS
        GodMode.Tick();
#endif

        AP?.ItemLogic?.ProcessQueue();

        // Work handed over from the websocket thread, such as teardown reaching into save data.
        MainThreadQueue.Drain();

        AP?.ShopIconService?.Tick();

        // Notifications raised while the HUD was hidden wait here until the game will show them.
        ApNotification.Flush();

        ArchipelagoHudIndicator.EnsureExists();

        // Polled, not evented. Recruit events fire before the Follower data lands.
        // Snail Shrines are five save booleans with no event.
        followerPollTimer += Time.unscaledDeltaTime;
        if (followerPollTimer >= FollowerPollIntervalSeconds)
        {
            followerPollTimer = 0f;
            AP?.FollowerMilestoneService?.Tick();
            AP?.SnailShrineService?.Tick();
            AP?.BroomService?.Tick();
            AP?.GoalService?.Tick();
            AP?.DeathLinkService?.Tick();

            AP?.DivineInspirationService?.Tick();

            AP?.CosmeticUnlockService?.Tick();
            AP?.CosmeticCheckService?.Tick();

            // Gated on the save, not the session. A held-back Temple upgrade or stalled opening
            // must finish while disconnected. Saves that never used Archipelago are left alone.
            if (AP?.IsConnected == true || AppliedItemStore.HasHistoryFor(SaveSlot.Current))
            {
                BaseUpgradeGuardPatch.Tick();
                OnboardingCompatibilityPatches.Tick();
            }

            AP?.EquipmentDisplayService?.Tick();

            // GameManager (:175) re-seeds fifteen cards into an empty collection on Awake.
            // Managed ones get taken back out.
            AP?.TarotService?.Tick();

            AP?.QuestGuideService?.Tick();

            // Hands back anything a session that ended in a crash or alt-F4 never returned.
            if (AP == null || !AP.IsConnected)
            {
                ManagedCollection<TarotCards.Card>.SettleIfOwed(
                    TarotCollectionBacking.Key,
                    new TarotCollectionBacking(),
                    TarotCollectionBacking.Noun,
                    TarotCollectionBacking.LegacyKey);

                // Its objectives live in the save file.
                // A crash would leave Archipelago lines in the quest log.
                QuestGuideService.SweepLoadedSaveOnce();
            }
        }
    }

    private const float FollowerPollIntervalSeconds = 1f;
    private float followerPollTimer;

    private void ArchipelagoConsoleCommand_OnArchipelagoCommandCalled(
        string url, int port, string slot, string password)
    {
        Log.LogDebug($"Connecting to {url}:{port} as {slot}");

        // An explicit connect replaces a pending retry on the old details.
        AP.StopReconnecting();

        StartCoroutine(AP.ConnectRoutine($"{url}:{port}", slot, password));
    }

    private void AP_OnClientDisconnect(string reason)
    {
        Log.LogWarning($"Archipelago client was disconnected from the server: {reason}");

        if (!isReconnecting && AP.Reconnecting)
        {
            isReconnecting = true;
            StartCoroutine(ReconnectAndReset());
        }
    }

    private System.Collections.IEnumerator ReconnectAndReset()
    {
        yield return StartCoroutine(AP.AttemptReconnection());
        isReconnecting = false;
    }

    private void CreateConfigurations()
    {
        SlotNameEntry = Config.Bind("Archipelago", "SlotName", "", "Change the default slot name");
        ServerNameEntry = Config.Bind("Archipelago", "ServerName", "archipelago.gg", "Change the default server name");
        PortEntry = Config.Bind("Archipelago", "Port", 38281, "Change the default port");
        PasswordEntry = Config.Bind("Archipelago", "Password", "", "Change the default password");

        PedestalsEnabled = Config.Bind("Displays", "EquipmentPedestals", true,
            "Show weapon and curse podiums in the base.");
        // Each display has its own anchor. The layout doesn't shift with the seed's weapon count.
        WeaponOriginX = Config.Bind("Displays", "WeaponOriginX", -16.64f,
            "World X of the first weapon podium.");
        WeaponOriginY = Config.Bind("Displays", "WeaponOriginY", -28.52f,
            "World Y of the weapon row.");
        CurseOriginX = Config.Bind("Displays", "CurseOriginX", 6.36f,
            "World X of the first curse podium.");
        CurseOriginY = Config.Bind("Displays", "CurseOriginY", -28.52f,
            "World Y of the curse row.");
        BookOriginX = Config.Bind("Displays", "BookOriginX", 0.86f,
            "World X of the collection book.");
        BookOriginY = Config.Bind("Displays", "BookOriginY", -28.52f,
            "World Y of the collection book.");
        PedestalSpacing = Config.Bind("Displays", "PedestalSpacing", 2f,
            "Distance between podiums within a row.");

        CollectionBookEnabled = Config.Bind("Displays", "CollectionBook", true,
            "Show the relic and tarot collection book in the base.");
    }

    internal static ConfigEntry<bool> PedestalsEnabled { get; private set; }
    internal static ConfigEntry<float> WeaponOriginX { get; private set; }
    internal static ConfigEntry<float> WeaponOriginY { get; private set; }
    internal static ConfigEntry<float> CurseOriginX { get; private set; }
    internal static ConfigEntry<float> CurseOriginY { get; private set; }
    internal static ConfigEntry<float> BookOriginX { get; private set; }
    internal static ConfigEntry<float> BookOriginY { get; private set; }
    internal static ConfigEntry<float> PedestalSpacing { get; private set; }
    internal static ConfigEntry<bool> CollectionBookEnabled { get; private set; }
}
