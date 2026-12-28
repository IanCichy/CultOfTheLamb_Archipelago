using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;

namespace Archipelago.CultOfTheLamb;

// Remembers what Archipelago owes a save: the upgrade reveals (UpgradeReveal).
// Its own file: memory is lost on a crash and the game save can't take new fields.
// Keyed by collection and save slot, not seed. Entries are stored by name.
internal static class ManagedCollectionStore
{
    private static string StorePath =>
        Path.Combine(Paths.ConfigPath, "archipelago_revoked_cards.txt");

    private static string KeyFor(string collection, int saveSlot) => $"{collection}.save{saveSlot}";

    internal static void Owe<T>(string collection, int saveSlot, IEnumerable<T> values)
        where T : struct, Enum
    {
        var names = new List<string>();
        foreach (var value in values)
        {
            // By name. A game update that reorders the enum can't return the wrong values
            names.Add(value.ToString());
        }

        Write(KeyFor(collection, saveSlot), string.Join(",", names.ToArray()));
    }

    // Names this game version doesn't know are skipped with a warning.
    internal static List<T> Owed<T>(string collection, int saveSlot)
        where T : struct, Enum
    {
        var result = new List<T>();

        if (!ReadAll().TryGetValue(KeyFor(collection, saveSlot), out var joined)
            || string.IsNullOrEmpty(joined))
        {
            return result;
        }

        foreach (var name in joined.Split(','))
        {
            if (name.Length == 0)
            {
                continue;
            }

            if (!Enum.IsDefined(typeof(T), name))
            {
                Log.LogWarning($"[AP] {StorePath} names a {typeof(T).Name} this game doesn't "
                    + $"have: '{name}' - skipping it.");
                continue;
            }

            result.Add((T)Enum.Parse(typeof(T), name));
        }

        return result;
    }

    internal static void Settle(string collection, int saveSlot)
    {
        Write(KeyFor(collection, saveSlot), null);
    }

    // Tarot rows from 0.10.1 and earlier, under "tarot.saveN" or a bare "saveN".
    // Nothing reads them now. Skipped here and dropped on the next write.
    private static bool IsOldTarotRow(string key) =>
        key.StartsWith("tarot.", StringComparison.Ordinal)
        || key.StartsWith("save", StringComparison.Ordinal);

    private static void Write(string key, string value)
    {
        var entries = ReadAll();

        if (value == null)
        {
            entries.Remove(key);
        }
        else
        {
            entries[key] = value;
        }

        try
        {
            var lines = new List<string>();
            foreach (var entry in entries)
            {
                lines.Add($"{entry.Key}={entry.Value}");
            }

            File.WriteAllLines(StorePath, lines.ToArray());
        }
        catch (Exception e)
        {
            // A lost record means a crash could cost the player an upgrade's effect.
            Log.LogWarning($"[AP] Could not write {StorePath}: {e.Message}");
        }
    }

    private static Dictionary<string, string> ReadAll()
    {
        var result = new Dictionary<string, string>();
        try
        {
            if (!File.Exists(StorePath))
            {
                return result;
            }

            foreach (var line in File.ReadAllLines(StorePath))
            {
                var split = line.IndexOf('=');
                if (split <= 0)
                {
                    continue;
                }

                var key = line.Substring(0, split);
                if (!IsOldTarotRow(key))
                {
                    result[key] = line.Substring(split + 1);
                }
            }
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Could not read {StorePath}: {e.Message}");
        }
        return result;
    }
}
