using System;
using System.Collections.Generic;
using Archipelago.MultiClient.Net;
using Newtonsoft.Json.Linq;

namespace Archipelago.CultOfTheLamb.Services;

// Sends cosmetic checks and grants cosmetic items.
// Checks are owned counts per region pool ("Darkwood - Follower Form 3" at three owned).
// Counts are read from the save. Cosmetic items are in no region pool and never count.
internal class CosmeticCheckService : IService
{
    private readonly ArchipelagoSession session;
    private readonly Dictionary<WorshipperData.DropLocation, List<long>> formLocations;
    private readonly Dictionary<DataManager.DecorationType, List<long>> decorationLocations;
    private readonly Dictionary<string, long> namedForms;
    private readonly Dictionary<string, string> formItems;
    private readonly Dictionary<string, string> decorationItems;

    private readonly HashSet<long> sent = new HashSet<long>();

    // Polled once a second. A full count walks every character.
    private float nextPoll;
    private bool loggedCountFailure;

    internal CosmeticCheckService(
        ArchipelagoSession session,
        Dictionary<WorshipperData.DropLocation, List<long>> formLocations,
        Dictionary<DataManager.DecorationType, List<long>> decorationLocations,
        Dictionary<string, long> namedForms,
        Dictionary<string, string> formItems,
        Dictionary<string, string> decorationItems)
    {
        this.session = session;
        this.formLocations = formLocations;
        this.decorationLocations = decorationLocations;
        this.namedForms = namedForms;
        this.formItems = formItems;
        this.decorationItems = decorationItems;
    }

    internal bool HasChecks =>
        formLocations.Count > 0 || decorationLocations.Count > 0 || namedForms.Count > 0;

    public void Register()
    {
        sent.Clear();
        nextPoll = 0f;
        Log.LogInfo($"[AP] Cosmetic checks active: {formLocations.Count} form pool(s), {decorationLocations.Count} decoration set(s), {formItems.Count + decorationItems.Count} cosmetic item name(s) known.");
    }

    public void Unregister()
    {
        sent.Clear();
    }

    internal void Tick()
    {
        if (!HasChecks || !SaveSlot.IsLoaded || UnityEngine.Time.unscaledTime < nextPoll)
        {
            return;
        }

        nextPoll = UnityEngine.Time.unscaledTime + 1f;

        try
        {
            foreach (var pair in formLocations)
            {
                SendUpTo(pair.Value, CountForms(pair.Key), $"{pair.Key} form");
            }

            foreach (var pair in decorationLocations)
            {
                SendUpTo(pair.Value, CountDecorations(pair.Key), $"{pair.Key} decoration");
            }

            foreach (var pair in namedForms)
            {
                if (DataManager.GetFollowerSkinUnlocked(pair.Key) && sent.Add(pair.Value)
                    && !session.Locations.AllLocationsChecked.Contains(pair.Value))
                {
                    Log.LogInfo($"[AP] Follower form '{pair.Key}' held, sending its check ({pair.Value})");
                    CheckSender.Send(session, pair.Value);
                }
            }
        }
        catch (Exception e)
        {
            if (!loggedCountFailure)
            {
                loggedCountFailure = true;
                Log.LogWarning($"[AP] Couldn't count cosmetic unlocks: {e}");
            }
        }
    }

    internal bool TryApplyItem(string itemName)
    {
        if (itemName == null)
        {
            return false;
        }

        if (formItems.TryGetValue(itemName, out var skin))
        {
            GrantForm(skin);
            return true;
        }

        if (decorationItems.TryGetValue(itemName, out var structure))
        {
            GrantDecoration(structure);
            return true;
        }

        return false;
    }

    private void SendUpTo(List<long> ids, int count, string what)
    {
        for (var i = 0; i < count && i < ids.Count; i++)
        {
            if (!sent.Add(ids[i]) || session.Locations.AllLocationsChecked.Contains(ids[i]))
            {
                continue;
            }

            Log.LogInfo($"[AP] {count} {what}(s) held, sending check {i + 1} ({ids[i]})");
            CheckSender.Send(session, ids[i]);
        }
    }

    // The game's random drop filter minus hidden forms, the same way the apworld counts the pools
    private static int CountForms(WorshipperData.DropLocation pool)
    {
        var characters = WorshipperData.Instance?.Characters;
        if (characters == null)
        {
            return 0;
        }

        var held = 0;
        foreach (var character in characters)
        {
            if (character?.Skin == null || character.Skin.Count == 0
                || character.DropLocation != pool || character.Invariant || character.Hidden)
            {
                continue;
            }

            var skin = character.Skin[0].Skin;
            if (string.IsNullOrEmpty(skin) || skin.Contains("Boss") || DataManager.OnBlackList(skin))
            {
                continue;
            }

            if (DataManager.GetFollowerSkinUnlocked(skin))
            {
                held++;
            }
        }

        return held;
    }

    private static int CountDecorations(DataManager.DecorationType set)
    {
        var held = 0;
        foreach (var type in DataManager.DecorationsForType(set))
        {
            if (!DataManager.OnDecorationBlacklist(type) && StructuresData.GetUnlocked(type))
            {
                held++;
            }
        }

        return held;
    }

    private static void GrantForm(string skin)
    {
        if (DataManager.GetFollowerSkinUnlocked(skin))
        {
            return;
        }

        try
        {
            DataManager.SetFollowerSkinUnlocked(skin);
            Log.LogInfo($"[AP] Follower form '{skin}' unlocked.");
        }
        catch (Exception e)
        {
            // SetFollowerSkinUnlocked records the form before raising its unlock event.
            // The popup handler can throw on the digit-stripped name.
            Log.LogWarning($"[AP] Follower form '{skin}' unlock raised an error: {e.Message}");
        }
    }

    private static void GrantDecoration(string structure)
    {
        StructureBrain.TYPES type;
        try
        {
            type = (StructureBrain.TYPES)Enum.Parse(typeof(StructureBrain.TYPES), structure);
        }
        catch (Exception)
        {
            Log.LogWarning($"[AP] Unknown decoration '{structure}', so nothing was unlocked.");
            return;
        }

        var unlocked = DataManager.Instance.UnlockedStructures;
        if (unlocked.Contains(type))
        {
            return;
        }

        // Not CompleteResearch, which queues a reveal popup on top of the item notification.
        // SetRevealed marks it seen, with no "new" badge.
        unlocked.Add(type);
        StructuresData.SetRevealed(type);
        Log.LogInfo($"[AP] Decoration '{structure}' unlocked.");
    }

    // Skips pools this game build doesn't have.
    // A renamed enum loses that block, not the connection.
    internal static Dictionary<TEnum, List<long>> ParsePools<TEnum>(
        IReadOnlyDictionary<string, object> slotData, string key) where TEnum : struct
    {
        var result = new Dictionary<TEnum, List<long>>();
        if (!slotData.TryGetValue(key, out var raw) || raw is not JObject pools)
        {
            return result;
        }

        foreach (var pool in pools)
        {
            if (!Enum.TryParse<TEnum>(pool.Key, out var parsed))
            {
                Log.LogWarning($"[AP] '{pool.Key}' in {key} isn't a pool this game has, so its checks can't be sent.");
                continue;
            }

            result[parsed] = pool.Value.ToObject<List<long>>();
        }

        return result;
    }
}
