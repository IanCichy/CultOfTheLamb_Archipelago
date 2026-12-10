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

// Connecting, reading slot data into services, and reconnecting.
public partial class ArchipelagoClient
{
    // With IsConnected and LastError this is the whole connection state, so no status enum.
    public bool Connecting { get; private set; }

    public string LastError { get; private set; }

    // Shown in the panel so a long backoff doesn't look stalled. 0 when the loop isn't running.
    public int ReconnectAttempt { get; private set; }

    // The server answered and refused us, as opposed to being unreachable. Retrying a refusal
    // never helps, so the reconnect loop stops on this.
    private bool loginRefused;

    private bool cancelReconnect;

    // Set when a login was dropped for the player to confirm this save.
    public string SaveWarning { get; private set; }

    private string warnedKey;
    private string waivedKey;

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

    // Connects on a thread so a slow or mistyped address doesn't freeze the game.
    public IEnumerator ConnectRoutine(string url, string slotName, string password = null)
    {
        // A second attempt would tear down the session the first is still building. Bail before
        // the last* fields are written, since AttemptReconnection replays those.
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

        // Teardown touches save data and Unity objects, so it runs here, not on the connect thread.
        TeardownSession();

        LoginResult result = null;
        Exception thrown = null;
        var finished = new StrongBox<bool>();

        // Its own thread rather than the pool, since it blocks for the whole timeout, and a
        // background one so a hung connect can't keep the game alive at quit.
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

        // Boxed because a captured local can't be volatile.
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

    // Touches no Unity API, so it is safe off the main thread.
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

        // The AP release we support, not the mod's version. The server refuses a login below its
        // minimum.
        return session.TryConnectAndLogin(
            "Cult of the Lamb",
            slotName,
            ItemsHandlingFlags.AllItems,
            new Version(0, 6, 6),
            password: password);
    }

    // Main thread only, because the services it builds register Harmony hooks and touch Unity.
    private void ProcessLoginResult(LoginResult result)
    {
        if (!result.Successful)
        {
            var failureResult = (LoginFailure)result;
            foreach (var err in failureResult.Errors)
            {
                Log.LogError($"[AP] {err}");
            }

            // A refused login leaves a connected socket, so nulling the session would orphan it.
            // Safe this early, since no handler or service has registered yet.
            TeardownSession(disconnect: true);

            // An unreachable server is a LoginFailure too, but only a real refusal has error codes.
            loginRefused = failureResult.ErrorCodes is { Length: > 0 };

            LastError = failureResult.Errors.Length > 0
                ? string.Join(" ", failureResult.Errors)
                : "The server refused the connection.";

            OnClientDisconnect?.Invoke(LastError);
            return;
        }

        var successResult = (LoginSuccessful)result;

        // Services write into the save as they register, and a reconnect never goes through the
        // panel's check. Not a refusal, so a reconnect during a loading screen tries again.
        if (!SaveSlot.IsLoaded)
        {
            Log.LogWarning("[AP] Logged in with no save loaded, so the session was closed. Load a save and connect again.");
            TeardownSession(disconnect: true);
            LastError = "Load a save before connecting.";
            OnClientDisconnect?.Invoke(LastError);
            return;
        }

        // Checked before any item is replayed into the save.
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

        // Before any service, since they read both mappings as soon as they register.
        BossKeyMapping.Populate(successResult.SlotData);
        RegionMapping.Populate(successResult.SlotData);

        // Logged, not enforced, because refusing the connection would be worse than saying so.
        var worldVersion = SlotData.GetString(successResult.SlotData, "worldVersion") ?? "unknown";
        Log.LogInfo($"[AP] Versions: client {ArchipelagoPlugin.PluginVersion}, apworld "
            + $"{worldVersion}." + (worldVersion != ArchipelagoPlugin.PluginVersion
                ? "  <-- MISMATCH: these should match; update whichever is older."
                : string.Empty));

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

        // Seeds from before the option keep the game's own 20.
        Patches.NarinderRitualPatch.RequiredFollowers = (int)SlotData.GetLong(successResult.SlotData, "narinderRitualFollowers", 20);
        Log.LogInfo($"[AP] The ritual before Narinder needs {Patches.NarinderRitualPatch.RequiredFollowers} Follower(s).");

        ConnectedPlayerName = session.Players.GetPlayerName(session.ConnectionInfo.Slot);

        session.MessageLog.OnMessageReceived += Session_OnMessageReceived;
        session.Socket.SocketClosed += Session_SocketClosed;
        session.Socket.ErrorReceived += Socket_ErrorReceived;
        ArchipelagoConsoleCommand.OnArchipelagoReconnectCommandCalled +=
            ArchipelagoConsoleCommand_OnArchipelagoReconnectCommandCalled;

        // Before any service, since shop panels and check popups read it. The scout is async, so
        // readers fall back to the location name until it lands.
        Scouts = new ScoutCache(session, "Cult of the Lamb");
        Scouts.ScoutAll();
        CheckNotifier.Scouts = Scouts;

        // Always registered, since the pacing caps are quality of life, not randomization.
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

            // TarotShopService sends the check; ShopIconService makes the slot look like one.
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

        // Also before ItemLogic. The weapon service also runs for legendary_weapons alone.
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

        // After both pools, which it reads. Always registered, since the collection book is worth
        // having with no equipment randomized.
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

        // GetLong reads a missing key as 0 (block), so an older seed without it gets vanilla.
        Patches.AchievementSuppression.Apply(
            !successResult.SlotData.ContainsKey("allowAchievements")
            || SlotData.GetLong(successResult.SlotData, "allowAchievements") > 0);

        // Always registered, since received cosmetics need it. Before ItemLogic, which feeds it.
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

        // unlock_all (1) and checks_plus_free (3) hand things over at connect, holding back
        // anything that is a check or in the pool. Not the free DI set, which needs DI randomized.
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

        // Reads the same keys the services above were gated on, so it never advertises a block
        // that isn't running this seed.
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

    // Weapons and curses differ only in their slot-data key names.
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

    // Keyed by TarotCards.Card enum name, which is what a BuyEntry exposes. Display names differ
    // completely ("The Burning Dead" is Skull).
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
            // Skip a malformed entry, since throwing during connect costs the whole session.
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
        Patches.NarinderRitualPatch.RequiredFollowers = 20;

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

    // Unregisters and nulls in one step, so a service can't be unregistered and left set.
    private static T Drop<T>(T service) where T : class, IService
    {
        service?.Unregister();
        return null;
    }

    public void Dispose()
    {
        TeardownSession(disconnect: true);
    }

    public void Disconnect()
    {
        // Outside the null-session guard: while a retry is pending there is no session, and
        // disconnecting means stop retrying.
        StopReconnecting();

        if (session == null)
        {
            return;
        }

        Dispose();
        // A clean disconnect has no error to report.
        LastError = null;
        OnClientDisconnect?.Invoke("Disconnected.");
    }

    private void Socket_ErrorReceived(Exception e, string message)
    {
        Log.LogDebug($"Error received: {e}, message: {message}");
        Reconnecting = true;
        Session_SocketClosed(message);
    }

    // Raised on the websocket thread, so the whole body is deferred. Teardown writes save-data
    // lists Update() iterates, and OnClientDisconnect reaches StartCoroutine, which needs the
    // main thread.
    private void Session_SocketClosed(string reason)
    {
        // A fast reconnect can replace the session before the deferred body runs, so it only
        // tears down the session this was raised for.
        var closed = session;

        // A requested disconnect unsubscribes first, so only unplanned drops get here.
        Reconnecting = true;

        MainThreadQueue.Enqueue(() =>
        {
            if (!ReferenceEquals(session, closed))
            {
                Log.LogDebug($"[AP] Ignoring a socket close superseded by a newer attempt: {reason}");
                return;
            }

            TeardownSession();

            LastError = reason;
            OnClientDisconnect?.Invoke(reason);
        });
    }

    // No attempt limit, since services work out what they owe on reconnect and a limit would give
    // up on a restarting server.
    public IEnumerator AttemptReconnection()
    {
        Log.LogDebug("[AP] Attempting to reconnect.");
        cancelReconnect = false;
        ReconnectAttempt = 0;

        while (!cancelReconnect)
        {
            ReconnectAttempt++;
            yield return new WaitForSeconds(ReconnectDelay(ReconnectAttempt));

            // The player stopping it during a long backoff is the normal case, not a race.
            if (cancelReconnect)
            {
                break;
            }

            // Quiet after the first few, since this can run for hours.
            var attemptLine = $"[AP] Reconnection attempt #{ReconnectAttempt}";
            if (ReconnectAttempt <= 5 || ReconnectAttempt % 10 == 0)
            {
                Log.LogInfo(attemptLine);
            }
            else
            {
                Log.LogDebug(attemptLine);
            }

            yield return ConnectRoutine(LastServerUrl, LastSlotName, LastPassword);

            if (IsConnected)
            {
                Log.LogInfo($"[AP] Reconnected to Archipelago after {ReconnectAttempt} attempt(s).");
                break;
            }

            // Looping against a server that's answering would also spam the host's console.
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

    // Reconnecting clears straight away so the panel responds to the click, not the end of the
    // backoff.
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
