using Archipelago.CultOfTheLamb.Console;
using Archipelago.CultOfTheLamb.Services;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.MessageLog.Messages;
using Newtonsoft.Json.Linq;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using UnityEngine;

namespace Archipelago.CultOfTheLamb;

// Connecting, reading slot data into services, and reconnecting. What each service does with
// its slot data lives in that service.
public partial class ArchipelagoClient
{
    // An attempt is in flight. With IsConnected and LastError that's the whole connection state,
    // so there is no separate status enum to fall out of step with them
    public bool Connecting { get; private set; }

    // Why the last attempt failed, in words a player can act on. Null when fine
    public string LastError { get; private set; }

    // Which retry the reconnect loop is on, or 0 when it isn't running. Shown in the panel so a
    // long backoff doesn't look like nothing is happening
    public int ReconnectAttempt { get; private set; }

    // The server answered and turned us away, rather than being unreachable. The reconnect loop
    // stops on this, since retrying a refusal never helps
    private bool loginRefused;

    // Asks the reconnect loop to stop at its next opportunity. See StopReconnecting
    private bool cancelReconnect;

    // Why the last login was dropped. Null when there is nothing to confirm
    public string SaveWarning { get; private set; }

    // The save key that raised the warning, and the one the player accepted it for
    private string warnedKey;
    private string waivedKey;

    // The player saw the warning and wants to connect anyway
    public void AcceptSaveWarning()
    {
        waivedKey = warnedKey;
        SaveWarning = null;
    }

    public void DismissSaveWarning()
    {
        warnedKey = null;
        SaveWarning = null;
    }

    // Connects without blocking the game, which a slow or mistyped address would otherwise freeze.
    // Run it with StartCoroutine
    public IEnumerator ConnectRoutine(string url, string slotName, string password = null)
    {
        // A second attempt spawns its own thread and tears down the session the first is still
        // building. Bail before the last* fields are written, since AttemptReconnection replays
        // those.
        if (Connecting)
        {
            Log.LogWarning("[AP] A connection attempt is already in flight - ignoring this one.");
            yield break;
        }

        LastServerUrl = url;
        LastSlotName = slotName;
        LastPassword = password;

        if (IsConnected)
        {
            Log.LogInfo("[AP] Reusing existing Archipelago session.");
            yield break;
        }

        Log.LogInfo($"[AP] Attempting to connect to Archipelago at {url}.");
        Connecting = true;
        LastError = null;
        SaveWarning = null;
        loginRefused = false;

        // Here rather than in ConnectToServer, which runs on the connect thread below. Teardown
        // reaches into save data and Unity objects, so it has to stay on the main thread.
        TeardownSession();

        LoginResult result = null;
        Exception thrown = null;
        var finished = new StrongBox<bool>();

        // ConnectToServer touches no Unity API, so it can run off the main thread. Its own thread
        // rather than the pool, since it blocks for the whole timeout, and a background one so a
        // hung connect can't keep the game alive at quit.
        new Thread(() =>
        {
            try
            {
                result = ConnectToServer(url, slotName, password);
            }
            catch (Exception e)
            {
                thrown = e;
            }
            Volatile.Write(ref finished.Value, true);
        })
        {
            IsBackground = true,
            Name = "Archipelago connect",
        }.Start();

        // Polled, never waited on, so a volatile flag is all it needs. Boxed because a captured
        // local can't be volatile.
        while (!Volatile.Read(ref finished.Value))
        {
            yield return null;
        }

        Connecting = false;

        if (thrown != null)
        {
            Fail($"Could not reach {url}: {thrown.Message}");
            yield break;
        }

        if (result == null)
        {
            Fail($"Could not reach {url}.");
            yield break;
        }

        ProcessLoginResult(result);
    }

    private void Fail(string reason)
    {
        LastError = reason;
        Connecting = false;
        Log.LogWarning($"[AP] {reason}");
        OnClientDisconnect?.Invoke(reason);
    }

    // Network only. Creates the session and tries to log in. Safe to call from any thread, since it
    // touches no Unity APIs. Returns null if the session can't be created
    private LoginResult ConnectToServer(string url, string slotName, string password)
    {
        try
        {
            session = ArchipelagoSessionFactory.CreateSession(url);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Failed to create session: {e.Message}");
            return null;
        }

        // The Archipelago protocol version, not the mod's. The server refuses a login below its
        // minimum, so this tracks the AP release we support (0.6.6), not manifest.json.
        return session.TryConnectAndLogin(
            "Cult of the Lamb",
            slotName,
            ItemsHandlingFlags.AllItems,
            new Version(0, 6, 6),
            password: password);
    }

    // Processes a login result. Must run on the Unity main thread, because it constructs every
    // service, and those register Harmony hooks and touch Unity APIs as they start
    private void ProcessLoginResult(LoginResult result)
    {
        if (!result.Successful)
        {
            var failureResult = (LoginFailure)result;
            foreach (var err in failureResult.Errors)
            {
                Log.LogError($"[AP] {err}");
            }

            // Not `session = null`: a refused login leaves a connected socket, so that would
            // orphan it and its polling loop. Safe this early, since the handlers attach on the
            // success path below and no service has registered yet.
            TeardownSession(disconnect: true);

            // An unreachable server is a LoginFailure too, with no error codes. Only the server's
            // own refusal has them, and only that should stop the reconnect loop.
            loginRefused = failureResult.ErrorCodes is { Length: > 0 };

            // The server's own wording ("Slot not found", a bad password) is what the player
            // needs, so it's passed through.
            LastError = failureResult.Errors.Length > 0
                ? string.Join(" ", failureResult.Errors)
                : "The server refused the connection.";

            // Same as Fail(), so anything subscribed hears about a refusal too.
            OnClientDisconnect?.Invoke(LastError);
            return;
        }

        var successResult = (LoginSuccessful)result;

        // Services write into the save as they register, so there has to be one. The panel checks
        // this too, but a reconnect never goes through the panel. Not a refusal: a reconnect that
        // lands during a loading screen should try again, and the menu patch stops it at the menu.
        if (!SaveSlot.IsLoaded)
        {
            Log.LogWarning("[AP] Logged in with no save loaded, so the session was closed. Load a save and connect again.");
            TeardownSession(disconnect: true);
            LastError = "Load a save before connecting.";
            OnClientDisconnect?.Invoke(LastError);
            return;
        }

        // Checked before any item is replayed into the save. A warning closes the session rather
        // than holding it open until the player answers.
        var storeKey = AppliedItemStore.BuildKey(session.RoomState?.Seed, session.ConnectionInfo.Slot);
        var warning = storeKey == waivedKey ? null : SaveOwnership.Warning(storeKey);
        if (warning != null)
        {
            Log.LogWarning($"[AP] Connection held for the player to confirm: {warning} [{storeKey}]");
            TeardownSession(disconnect: true);
            warnedKey = storeKey;
            SaveWarning = warning;

            // Also stops the reconnect loop
            loginRefused = true;
            LastError = "Waiting for you to confirm this save.";
            OnClientDisconnect?.Invoke(LastError);
            return;
        }

        // From the first connect on we recognize this save even if no item has arrived
        waivedKey = null;
        AppliedItemStore.Claim(storeKey);

        Log.LogInfo("[AP] Connected!");

        // Before any service is constructed, because both mappings are empty until this runs and
        // the services below read them as soon as they register.
        BossKeyMapping.Populate(successResult.SlotData);
        RegionMapping.Populate(successResult.SlotData);

        // Both halves on one line, since the pair is what matters and a player's log is how a
        // mismatch gets spotted. Not enforced, because refusing the connection would be worse than
        // saying so.
        var worldVersion = SlotData.GetString(successResult.SlotData, "worldVersion") ?? "unknown";
        Log.LogInfo($"[AP] Versions: client {ArchipelagoPlugin.PluginVersion}, apworld "
            + $"{worldVersion}." + (worldVersion != ArchipelagoPlugin.PluginVersion
                ? "  <-- MISMATCH: these should match; update whichever is older."
                : string.Empty));

        // The free region first, then the order a progressive seed opens the rest in.
        var regionOrder = new List<string>();
        if (successResult.SlotData.TryGetValue("regionOrder", out var regionOrderObj)
            && regionOrderObj is JArray regionOrderArray)
        {
            regionOrder = regionOrderArray.ToObject<List<string>>();
        }
        else
        {
            Log.LogWarning("[AP] No regionOrder in slot data - region unlocking won't work this session.");
        }

        // Win condition, from worlds/cult_of_the_lamb/options.py (Goal / RequiredCount).
        var goal = GoalService.GoalBishops;
        var requiredCount = 4;
        if (successResult.SlotData.TryGetValue("goal", out var goalObj))
        {
            goal = Convert.ToInt32(goalObj);
        }
        if (successResult.SlotData.TryGetValue("requiredCount", out var requiredCountObj))
        {
            requiredCount = Convert.ToInt32(requiredCountObj);
        }
        var goalText = goal switch
        {
            GoalService.GoalNarinder => "narinder (required count does not apply)",
            GoalService.GoalEarlyNarinder =>
                $"early_narinder, {requiredCount} Bishop(s) open the Gateway",
            GoalService.GoalWitnesses => $"witnesses, required: {requiredCount}",
            _ => $"bishops, required: {requiredCount}",
        };
        Log.LogInfo($"[AP] Goal: {goalText}.");

        ConnectedPlayerName = session.Players.GetPlayerName(session.ConnectionInfo.Slot);

        session.MessageLog.OnMessageReceived += Session_OnMessageReceived;
        session.Socket.SocketClosed += Session_SocketClosed;
        session.Socket.ErrorReceived += Socket_ErrorReceived;
        ArchipelagoConsoleCommand.OnArchipelagoReconnectCommandCalled +=
            ArchipelagoConsoleCommand_OnArchipelagoReconnectCommandCalled;

        // Before any service, because both the shop panels and the sent-check popups read it.
        // The scout is async, so this only starts the round trip. Every reader falls back to
        // the location name until it lands.
        Scouts = new ScoutCache(session, "Cult of the Lamb");
        Scouts.ScoutAll();
        CheckNotifier.Scouts = Scouts;

        // Unconditional, because the pacing caps are quality of life rather than randomization
        // settings, so they apply whether or not the matching block is being randomized this seed.
        EconomyService = new EconomyService(
            (int)SlotData.GetLong(successResult.SlotData, "divineInspirationDevotionCap"),
            (int)SlotData.GetLong(successResult.SlotData, "sermonXpCap"),
            (int)SlotData.GetLong(successResult.SlotData, "buildTimeCap"));
        EconomyService.Register();

        LocationCheckService = new LocationCheckService(session);
        LocationCheckService.Register();
        // Missing means a seed older than the key, and those were always gated.
        var regionsGated = !successResult.SlotData.TryGetValue("randomizeRegionAccess", out var gatedObj)
            || Convert.ToBoolean(gatedObj);
        RegionUnlockService = new RegionUnlockService(regionOrder, regionsGated,
            SlotData.ParseNameMap(successResult.SlotData, "regionItems"));
        RegionUnlockService.Register();
        GoalService = new GoalService(session, goal, requiredCount);
        GoalService.Register();

        // Sermon randomization is optional per seed. When it's off we leave the vanilla
        // pick-an-upgrade flow completely untouched rather than registering an inert service.
        if (SlotData.GetBool(successResult.SlotData, "randomizeSermonUpgrades"))
        {
            SermonService = new SermonService(
                session,
                ParseSermonUpgrades(successResult.SlotData),
                SlotData.GetLong(successResult.SlotData, "sermonLocationBaseId"),
                (int)SlotData.GetLong(successResult.SlotData, "sermonLocationCount"));
            SermonService.Register();
        }

        if (SlotData.GetBool(successResult.SlotData, "followerMilestoneChecks"))
        {
            FollowerMilestoneService = new FollowerMilestoneService(
                session,
                SlotData.GetLong(successResult.SlotData, "followerLocationBaseId"),
                (int)SlotData.GetLong(successResult.SlotData, "followerLocationCount"));
            FollowerMilestoneService.Register();
        }

        if (SlotData.GetBool(successResult.SlotData, "tarotShopChecks"))
        {
            var tarotShopLocations = ParseTarotShopLocations(successResult.SlotData);

            TarotShopService = new TarotShopService(session, tarotShopLocations);
            TarotShopService.Register();

            // Same mapping, different job. TarotShopService sends the check, and ShopIconService
            // makes the slot look like one beforehand.
            ShopIconService = new ShopIconService(session, tarotShopLocations, Scouts);
            ShopIconService.Register();
        }

        if (SlotData.GetBool(successResult.SlotData, "snailShrineChecks"))
        {
            SnailShrineService = new SnailShrineService(
                session,
                SlotData.GetLong(successResult.SlotData, "snailLocationBaseId"),
                (int)SlotData.GetLong(successResult.SlotData, "snailLocationCount"));
            SnailShrineService.Register();
        }

        var deathLinkMode = (int)SlotData.GetLong(successResult.SlotData, "deathLink");
        if (deathLinkMode != Services.DeathLinkService.ModeOff)
        {
            DeathLinkService = new Services.DeathLinkService(
                session,
                deathLinkMode,
                (int)SlotData.GetLong(successResult.SlotData, "deathLinkCooldown"),
                (int)SlotData.GetLong(successResult.SlotData, "deathLinkFaithLoss"),
                (int)SlotData.GetLong(successResult.SlotData, "deathLinkAmnesty"),
                session.Players.GetPlayerAlias(session.ConnectionInfo.Slot) ?? "Someone");
            DeathLinkService.Register();
        }

        // Before ItemLogic, because registering empties the collection and ItemLogic's backlog
        // drain immediately replays whatever the player has already been sent back into it.
        if (SlotData.GetBool(successResult.SlotData, "randomizeTarotCards"))
        {
            TarotService = new TarotService(
                session,
                TarotService.ParseCards(successResult.SlotData),
                TarotService.ParseCardLocations(successResult.SlotData),
                TarotService.ParseStartingCards(successResult.SlotData));
            TarotService.Register();
        }

        // Also before ItemLogic, since its backlog drain rebuilds what has been granted. The
        // weapon service also runs for legendary_weapons alone, with nothing to manage.
        var randomizeWeapons = SlotData.GetBool(successResult.SlotData, "randomizeWeapons");
        var legendaryChance = SlotData.GetFloat(successResult.SlotData, "legendaryWeaponChance");

        if (randomizeWeapons || legendaryChance > 0f)
        {
            WeaponPoolService = BuildEquipmentService(
                successResult.SlotData, weapons: true, randomizeWeapons, legendaryChance);
            WeaponPoolService.Register();
        }

        if (SlotData.GetBool(successResult.SlotData, "randomizeCurses"))
        {
            CursePoolService = BuildEquipmentService(successResult.SlotData, weapons: false);
            CursePoolService.Register();
        }

        // After both pools, since it reads what each one manages. Always registered, because the
        // collection book it places is worth having in a seed that randomizes no equipment.
        EquipmentDisplayService = new EquipmentDisplayService(
            WeaponPoolService, CursePoolService,
            ArchipelagoPlugin.PedestalsEnabled, ArchipelagoPlugin.CollectionBookEnabled,
            ArchipelagoPlugin.PedestalSpacing,
            ArchipelagoPlugin.WeaponOriginX, ArchipelagoPlugin.WeaponOriginY,
            ArchipelagoPlugin.CurseOriginX, ArchipelagoPlugin.CurseOriginY,
            ArchipelagoPlugin.BookOriginX, ArchipelagoPlugin.BookOriginY,
            // The Teleport curses only exist with Woolhaven, since their sermon upgrade sits
            // behind Major_DLC_Sermon_Packs, so without it there's nothing to display.
            SlotData.GetBool(successResult.SlotData, "includeWoolhaven"));
        EquipmentDisplayService.Register();

        if (SlotData.GetBool(successResult.SlotData, "buildingChecks"))
        {
            BuildingService = new BuildingService(
                session, BuildingService.ParseLocations(successResult.SlotData));
            BuildingService.Register();
        }

        if (SlotData.GetBool(successResult.SlotData, "broomChecks"))
        {
            BroomService = new BroomService(
                session,
                SlotData.GetLong(successResult.SlotData, "broomLocationBaseId"),
                (int)SlotData.GetLong(successResult.SlotData, "broomLocationCount"));
            BroomService.Register();
        }

        var diMode = (int)SlotData.GetLong(successResult.SlotData, "divineInspirationMode");
        if (diMode != DivineInspirationService.ModeOff)
        {
            DivineInspirationService = new DivineInspirationService(
                session,
                diMode,
                SlotData.GetLong(successResult.SlotData, "divineInspirationLocationBaseId"),
                (int)SlotData.GetLong(successResult.SlotData, "divineInspirationLocationCount"),
                DivineInspirationService.ParseUpgrades(successResult.SlotData),
                SlotData.GetString(successResult.SlotData, "divineInspirationPointItem"),
                (int)SlotData.GetLong(successResult.SlotData, "divineInspirationShuffle"),
                (int)SlotData.GetLong(successResult.SlotData, "divineInspirationShuffleSeed"),
                DivineInspirationService.ParseProgressive(successResult.SlotData),
                DivineInspirationService.ParseFreeUpgrades(successResult.SlotData));
            DivineInspirationService.Register();
        }

        // A seed from before this option has no key, and GetLong reads a missing key as 0,
        // which would block. So no key means the game's own behaviour.
        Patches.AchievementSuppression.Apply(
            !successResult.SlotData.ContainsKey("allowAchievements")
            || SlotData.GetLong(successResult.SlotData, "allowAchievements") > 0);

        // Always registered, since received cosmetics need it even in a seed with no cosmetic
        // checks. Before ItemLogic, which hands it those items.
        var formPools = CosmeticCheckService.ParsePools<WorshipperData.DropLocation>(
            successResult.SlotData, "formLocations");
        var decorationSets = CosmeticCheckService.ParsePools<DataManager.DecorationType>(
            successResult.SlotData, "decorationLocations");
        var namedForms = SlotData.ParseIdMap(successResult.SlotData, "namedFormLocations", optional: true);
        CosmeticCheckService = new CosmeticCheckService(
            session, formPools, decorationSets, namedForms,
            SlotData.ParseNameMap(successResult.SlotData, "formItems"),
            SlotData.ParseNameMap(successResult.SlotData, "decorationItems"));
        CosmeticCheckService.Register();

        // unlock_all (1) and checks_plus_free (3) hand things over at connect. Its own service
        // rather than the free Divine Inspiration set, which is only read when the tree is
        // randomized. With checks on, what they count and what's in the pool is held back.
        var formsMode = SlotData.GetLong(successResult.SlotData, "followerForms");
        var decorationsMode = SlotData.GetLong(successResult.SlotData, "decorations");
        var pooledForms = new HashSet<string>(
            SlotData.ParseNames(successResult.SlotData, "pooledForms"));
        // A named check's form is as much a check as a pool's, so it isn't handed over either.
        pooledForms.UnionWith(namedForms.Keys);
        var cosmetics = new CosmeticUnlockService(
            DivineInspirationService.ParseUpgradeList(
                successResult.SlotData, "freeDecorationUpgrades", "decorations"),
            decorationsMode == 1 || decorationsMode == 3,
            formsMode == 1 || formsMode == 3,
            new HashSet<WorshipperData.DropLocation>(formPools.Keys),
            pooledForms,
            new HashSet<DataManager.DecorationType>(decorationSets.Keys));
        if (cosmetics.HasWork)
        {
            CosmeticUnlockService = cosmetics;
            CosmeticUnlockService.Register();
        }

        // Guidance only, so it creates no location and sends no check. It reads the same
        // slot-data keys the services above were gated on, so it can never advertise a block that
        // isn't running this seed.
        if (SlotData.GetBool(successResult.SlotData, "objectiveGuide"))
        {
            QuestGuideService = new QuestGuideService(
                session,
                (GuideHudMode)(int)SlotData.GetLong(successResult.SlotData, "objectiveGuidePinning"),
                goal,
                requiredCount,
                regionOrder,
                successResult.SlotData);
            QuestGuideService.Register();
        }

        var questTrimMode = (int)SlotData.GetLong(successResult.SlotData, "vanillaFollowerQuests");
        if (questTrimMode != QuestTrimService.Unchanged)
        {
            QuestTrimService = new QuestTrimService(questTrimMode);
            QuestTrimService.Register();
        }

        ItemLogic = new ArchipelagoItemLogicController(
            session, RegionUnlockService, SermonService, TarotService,
            WeaponPoolService, CursePoolService, DivineInspirationService, CosmeticCheckService);
        ItemLogic.Register();
    }

    // One EquipmentPoolService, weapons or curses. The two halves read four differently-named
    // slot-data keys and are otherwise identical, so the naming lives here rather than being
    // duplicated at both call sites
    private EquipmentPoolService BuildEquipmentService(
        IReadOnlyDictionary<string, object> slotData,
        bool weapons,
        bool randomizing = true,
        float legendaryChance = 0f)
    {
        var prefix = weapons ? "weapon" : "curse";
        var starting = weapons ? "startingWeapons" : "startingCurses";

        return new EquipmentPoolService(
            session,
            weapons,
            EquipmentPoolService.ParseFamilies(slotData, prefix + "Items"),
            EquipmentPoolService.ParseLocations(slotData, prefix + "Locations"),
            EquipmentPoolService.ParseStarting(slotData, starting),
            randomizing,
            legendaryChance);
    }

    // Sermon item name -> the UpgradeSystem.Type names it unlocks, in order
    private static Dictionary<string, List<string>> ParseSermonUpgrades(
        IReadOnlyDictionary<string, object> slotData)
    {
        var result = SlotData.ParseNameLists(slotData, "sermonUpgrades");

        if (result.Count == 0)
        {
            Log.LogWarning("[AP] Sermon randomization is on but slot data has no sermonUpgrades "
                + "mapping - sermon items won't grant anything.");
        }

        return result;
    }

    // TarotCards.Card enum name -> location id. Keyed by enum name because that's what a
    // BuyEntry exposes. Display names differ completely ("The Burning Dead" is Skull)
    private static Dictionary<string, long> ParseTarotShopLocations(
        IReadOnlyDictionary<string, object> slotData)
    {
        var result = new Dictionary<string, long>();

        if (!slotData.TryGetValue("tarotShopLocations", out var raw) || raw is not JObject mapping)
        {
            Log.LogWarning("[AP] Tarot shop checks are on but slot data has no "
                + "tarotShopLocations mapping - shop purchases won't send checks.");
            return result;
        }

        foreach (var entry in mapping)
        {
            // Skip a malformed entry rather than throwing. This runs during connect, so an
            // exception costs the whole session instead of the one shop check we can't read.
            try
            {
                result[entry.Key] = entry.Value.ToObject<long>();
            }
            catch (Exception e)
            {
                Log.LogWarning("[AP] Slot data has a non-numeric location id for tarot shop "
                    + $"slot '{entry.Key}': {e.Message} - that slot won't send a check.");
            }
        }

        return result;
    }

    // Unsubscribes the session's events and clears it. Disconnects the socket too, if asked and
    // it's still open
    private void TeardownSession(bool disconnect = false)
    {
        if (session == null)
        {
            return;
        }

        session.MessageLog.OnMessageReceived -= Session_OnMessageReceived;
        session.Socket.SocketClosed -= Session_SocketClosed;
        session.Socket.ErrorReceived -= Socket_ErrorReceived;
        ArchipelagoConsoleCommand.OnArchipelagoReconnectCommandCalled -=
            ArchipelagoConsoleCommand_OnArchipelagoReconnectCommandCalled;

        Patches.AchievementSuppression.Reset();

        LocationCheckService = Drop(LocationCheckService);
        RegionUnlockService = Drop(RegionUnlockService);
        GoalService = Drop(GoalService);
        DeathLinkService = Drop(DeathLinkService);
        SermonService = Drop(SermonService);
        FollowerMilestoneService = Drop(FollowerMilestoneService);
        TarotShopService = Drop(TarotShopService);
        ShopIconService = Drop(ShopIconService);
        TarotService = Drop(TarotService);
        SnailShrineService = Drop(SnailShrineService);
        WeaponPoolService = Drop(WeaponPoolService);
        CursePoolService = Drop(CursePoolService);
        EquipmentDisplayService = Drop(EquipmentDisplayService);
        DivineInspirationService = Drop(DivineInspirationService);
        BuildingService = Drop(BuildingService);
        BroomService = Drop(BroomService);
        CosmeticUnlockService = Drop(CosmeticUnlockService);
        CosmeticCheckService = Drop(CosmeticCheckService);
        QuestGuideService = Drop(QuestGuideService);
        QuestTrimService = Drop(QuestTrimService);
        EconomyService = Drop(EconomyService);
        CheckNotifier.Scouts = null;
        Scouts = null;
        ItemLogic = Drop(ItemLogic);

        // Seed-specific, so they must not survive into the next connection.
        BossKeyMapping.Clear();
        RegionMapping.Clear();

        if (disconnect && session.Socket.Connected)
        {
            session.Socket.DisconnectAsync();
        }

        session = null;
    }

    // One line per service in TeardownSession, so a service can't be unregistered and left set,
    // which is how DeathLinkService outlived its session.
    private static T Drop<T>(T service) where T : class, IService
    {
        service?.Unregister();
        return null;
    }

    public void Dispose()
    {
        TeardownSession(disconnect: true);
    }

    // A disconnect the player asked for, such as from the console command
    public void Disconnect()
    {
        // First, and outside the null-session guard, because "disconnect" while a retry is
        // pending means stop retrying, and at that moment there is no session to tear down.
        StopReconnecting();

        if (session == null)
        {
            return;
        }

        Dispose();
        // Asked for, so there's nothing to report. This is what distinguishes a clean
        // disconnect from a failed one.
        LastError = null;
        OnClientDisconnect?.Invoke("Disconnected.");
    }

    private void Socket_ErrorReceived(Exception e, string message)
    {
        Log.LogDebug($"Error received: {e}, message: {message}");
        Reconnecting = true;
        Session_SocketClosed(message);
    }

    // The socket dropped, on the MultiClient websocket thread. The whole body is deferred, not
    // just the teardown. TeardownSession writes to save-data lists that Update() is iterating,
    // and OnClientDisconnect reaches StartCoroutine, which Unity refuses off the main thread
    private void Session_SocketClosed(string reason)
    {
        // Deferring opens a race. A fast reconnect can replace the session before this runs, and
        // tearing that one down would drop a live connection. So only fire while the session this
        // was raised for is still current.
        var closed = session;

        // Only unplanned drops get here, a host restarting their server included, so all of them
        // retry. A disconnect the player asked for unsubscribes this first.
        Reconnecting = true;

        MainThreadQueue.Enqueue(() =>
        {
            if (!ReferenceEquals(session, closed))
            {
                Log.LogDebug($"[AP] Ignoring a socket close superseded by a newer attempt: {reason}");
                return;
            }

            TeardownSession();

            // Dropped rather than asked to stop, so it's reported as the last error.
            LastError = reason;
            OnClientDisconnect?.Invoke(reason);
        });
    }

    // Retries a dropped connection until it works, the server refuses, or the player stops it.
    // No limit, since services work out what they owe on reconnect and a limit would give up on a
    // restarting server. The wait grows so a long outage isn't hammered
    public IEnumerator AttemptReconnection()
    {
        Log.LogDebug("[AP] Attempting to reconnect.");
        cancelReconnect = false;
        ReconnectAttempt = 0;

        while (!cancelReconnect)
        {
            ReconnectAttempt++;
            yield return new WaitForSeconds(ReconnectDelay(ReconnectAttempt));

            // Checked again after the wait, not just at the top, because the backoff is long
            // enough that the player acting inside it is the expected case rather than a race.
            if (cancelReconnect)
            {
                break;
            }

            // Quiet after the first few. This can run for hours, and a line every thirty seconds
            // buries whatever the player opened the log to find.
            var attemptLine = $"[AP] Reconnection attempt #{ReconnectAttempt}";
            if (ReconnectAttempt <= 5 || ReconnectAttempt % 10 == 0)
            {
                Log.LogInfo(attemptLine);
            }
            else
            {
                Log.LogDebug(attemptLine);
            }

            // Same routine the panel's Connect button uses, so there is one code path for
            // talking to the server and a fix to either can't drift away from the other.
            yield return ConnectRoutine(LastServerUrl, LastSlotName, LastPassword);

            if (IsConnected)
            {
                Log.LogInfo($"[AP] Reconnected to Archipelago after {ReconnectAttempt} attempt(s).");
                break;
            }

            // Unreachable is worth retrying, and refused isn't. Looping forever against a server
            // that's answering would also spam the host's console, not just ours.
            if (loginRefused)
            {
                Log.LogError($"[AP] The server refused the reconnection, so giving up: {LastError}");
                Dispose();
                break;
            }
        }

        if (cancelReconnect)
        {
            Log.LogInfo("[AP] Stopped trying to reconnect.");
        }

        Reconnecting = false;
        ReconnectAttempt = 0;
    }

    // 3s, doubling to a 30s ceiling, so 3, 6, 12, 24, 30, 30
    private static float ReconnectDelay(int attempt) =>
        Mathf.Min(3f * Mathf.Pow(2f, attempt - 1), 30f);

    // Ends the retry loop, which otherwise only stops by connecting or being refused. Reconnecting
    // clears straight away so the panel responds to the click, not the end of the backoff
    public void StopReconnecting()
    {
        if (!Reconnecting)
        {
            return;
        }

        cancelReconnect = true;
        Reconnecting = false;
    }

    private void Session_OnMessageReceived(LogMessage message)
    {
        Log.LogInfo($"[AP] {message}");
    }

    private void ArchipelagoConsoleCommand_OnArchipelagoReconnectCommandCalled()
    {
        Reconnecting = true;
        Dispose();
        OnClientDisconnect?.Invoke("Manual reconnect requested.");
    }
}
