using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Archipelago.CultOfTheLamb;

// Newtonsoft delivers nested values as JObject and JArray, and every scalar boxed. Bad entries are
// skipped, not thrown, since an exception during connect costs the whole session.
internal static class SlotData
{
    internal static bool GetBool(IReadOnlyDictionary<string, object> slotData, string key) =>
        slotData.TryGetValue(key, out var value) && Convert.ToBoolean(value);

    internal static long GetLong(
        IReadOnlyDictionary<string, object> slotData, string key, long fallback = 0L) =>
        slotData.TryGetValue(key, out var value) ? Convert.ToInt64(value) : fallback;

    internal static float GetFloat(IReadOnlyDictionary<string, object> slotData, string key) =>
        slotData.TryGetValue(key, out var value) ? Convert.ToSingle(value) : 0f;

    internal static string GetString(IReadOnlyDictionary<string, object> slotData, string key) =>
        slotData.TryGetValue(key, out var value) ? value?.ToString() : null;

    internal static List<long> ParseIdValues(
        IReadOnlyDictionary<string, object> slotData, string key)
    {
        var result = new List<long>();

        if (!slotData.TryGetValue(key, out var raw) || raw is not JObject mapping)
        {
            return result;
        }

        foreach (var entry in mapping)
        {
            try
            {
                result.Add(entry.Value.ToObject<long>());
            }
            catch (Exception)
            {
                // Already warned about by whichever service owns this mapping.
            }
        }

        return result;
    }

    internal static Dictionary<string, string> ParseNameMap(
        IReadOnlyDictionary<string, object> slotData, string key)
    {
        if (!slotData.TryGetValue(key, out var raw) || raw is not JObject mapping)
        {
            return new Dictionary<string, string>();
        }

        return mapping.ToObject<Dictionary<string, string>>();
    }

    internal static List<string> ParseNames(
        IReadOnlyDictionary<string, object> slotData, string key)
    {
        if (!slotData.TryGetValue(key, out var raw) || raw is not JArray names)
        {
            return new List<string>();
        }

        return names.ToObject<List<string>>();
    }

    internal static Dictionary<string, List<string>> ParseNameLists(
        IReadOnlyDictionary<string, object> slotData, string key)
    {
        var result = new Dictionary<string, List<string>>();

        if (!slotData.TryGetValue(key, out var raw) || raw is not JObject mapping)
        {
            return result;
        }

        foreach (var entry in mapping)
        {
            if (entry.Value is JArray names)
            {
                result[entry.Key] = names.ToObject<List<string>>();
            }
        }

        return result;
    }

    // optional is for a key older seeds don't have, so its absence isn't worth a warning.
    internal static Dictionary<string, long> ParseIdMap(
        IReadOnlyDictionary<string, object> slotData, string key, bool optional = false)
    {
        var result = new Dictionary<string, long>();

        if (!slotData.TryGetValue(key, out var raw) || raw is not JObject mapping)
        {
            if (!optional)
            {
                Log.LogWarning($"[AP] Slot data has no '{key}' mapping.");
            }

            return result;
        }

        foreach (var entry in mapping)
        {
            try
            {
                result[entry.Key] = entry.Value.ToObject<long>();
            }
            catch (Exception e)
            {
                Log.LogWarning($"[AP] '{key}' has a non-numeric id for '{entry.Key}': "
                    + $"{e.Message} - skipping it.");
            }
        }

        return result;
    }

    // A name this build of the game doesn't have most likely means a seed from a newer apworld.
    // Warns and returns false, since losing one upgrade beats losing the session.
    internal static bool TryParseEnum<T>(string name, string owner, out T value) where T : struct
    {
        value = default;

        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        if (!Enum.IsDefined(typeof(T), name))
        {
            Log.LogWarning($"[AP] Slot data names a {typeof(T).Name} this game doesn't have: "
                + $"'{name}' - skipping it for '{owner}'.");
            return false;
        }

        value = (T)Enum.Parse(typeof(T), name);
        return true;
    }
}
