using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb;

// Counts copies of each progressive item. The Nth copy gives the Nth tier.
// Counts copies, not tiers held: every item replays on reconnect, and N copies must stay N tiers.
// Lives on a service rebuilt every connect. Never make it static or save it.
internal class ProgressiveGrant
{
    private readonly Dictionary<string, int> granted = new();

    // False, with a warning, when more copies arrive than the item has tiers.
    // That means the pool and the tier table disagree.
    internal bool TryTake(string itemName, int tierCount, out int tierIndex)
    {
        granted.TryGetValue(itemName, out tierIndex);

        if (tierIndex >= tierCount)
        {
            Log.LogWarning($"[AP] Received more copies of '{itemName}' than it has tiers "
                + $"({tierCount}) - ignoring the extra.");
            return false;
        }

        granted[itemName] = tierIndex + 1;
        return true;
    }

    // Forgets everything, for a service that outlives one connection
    internal void Clear()
    {
        granted.Clear();
    }
}
