using System;
using System.Collections.Generic;
using System.Linq;

namespace Archipelago.CultOfTheLamb;

// The Divine Inspiration shuffle as a pure function of the tiers and a seed. Kept free of
// game types so the same code can be run outside the game to check layouts across many seeds.
internal static class TreeShuffle
{
    // Pinned upgrades keep their slots. Essentials go to random free slots in the first
    // earlyTiers tiers, and everything else fills the slots left over, so tier sizes never change.
    internal static List<List<T>> Build<T>(
        List<List<T>> tiers,
        ISet<T> pinned,
        ISet<T> essentials,
        IEnumerable<T[]> chains,
        int earlyTiers,
        int seed)
    {
        var random = new Random(seed);

        var slots = new List<(int Tier, int Index)>();
        for (var t = 0; t < tiers.Count; t++)
        {
            for (var i = 0; i < tiers[t].Count; i++)
            {
                if (!pinned.Contains(tiers[t][i]))
                {
                    slots.Add((t, i));
                }
            }
        }

        var movable = slots.Select(s => tiers[s.Tier][s.Index]).ToList();
        var early = movable.Where(essentials.Contains).ToList();
        var rest = movable.Where(u => !essentials.Contains(u)).ToList();

        var earlySlots = slots.Where(s => s.Tier < earlyTiers).ToList();
        if (earlySlots.Count < early.Count)
        {
            throw new InvalidOperationException(
                $"{early.Count} essential upgrades but only {earlySlots.Count} free slots in the "
                + $"first {earlyTiers} tiers");
        }

        Shuffle(earlySlots, random);
        Shuffle(early, random);
        Shuffle(rest, random);

        var result = tiers.Select(t => t.ToList()).ToList();
        var taken = new HashSet<(int Tier, int Index)>();

        for (var i = 0; i < early.Count; i++)
        {
            var slot = earlySlots[i];
            result[slot.Tier][slot.Index] = early[i];
            taken.Add(slot);
        }

        var next = 0;
        foreach (var slot in slots)
        {
            if (!taken.Contains(slot))
            {
                result[slot.Tier][slot.Index] = rest[next++];
            }
        }

        ReorderSets(result, chains, pinned);

        return result;
    }

    // Puts each chain back in order so a II or III never sits in an earlier tier than its I
    private static void ReorderSets<T>(List<List<T>> tree, IEnumerable<T[]> chains, ISet<T> pinned)
    {
        foreach (var chain in chains)
        {
            // A member the tree doesn't have (renamed by a game update) drops out of its chain, so
            // the rest still sorts and the shuffle isn't lost over one name
            var members = chain.Where(u => !pinned.Contains(u) && tree.Any(t => t.Contains(u))).ToList();
            var positions = members.Select(u => Find(tree, u)).ToList();

            // sort in order
            positions.Sort((a, b) => a.Tier.CompareTo(b.Tier));
            for (var i = 0; i < members.Count; i++)
            {
                tree[positions[i].Tier][positions[i].Index] = members[i];
            }
        }
    }

    private static (int Tier, int Index) Find<T>(List<List<T>> tree, T value)
    {
        for (var t = 0; t < tree.Count; t++)
        {
            var i = tree[t].IndexOf(value);
            if (i >= 0)
            {
                return (t, i);
            }
        }

        throw new InvalidOperationException($"{value} isn't in the tree");
    }

    // Same seed rebuilds the same tree with this shuffle
    private static void Shuffle<T>(IList<T> values, Random random)
    {
        for (var i = values.Count - 1; i > 0; i--)
        {
            var j = random.Next(i + 1);
            (values[i], values[j]) = (values[j], values[i]);
        }
    }
}
