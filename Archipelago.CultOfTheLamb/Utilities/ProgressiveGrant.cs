using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb;

// A progressive item arrives several times and the Nth copy gives the Nth tier. It counts copies
// instead of checking which tiers you hold, because every item replays on reconnect and "give the
// first tier not held" would turn N copies into 2N tiers. The count is only safe because it lives
// on a service rebuilt every connect, so a replay starts from zero. Never make it static or save.
internal class ProgressiveGrant
{
    private readonly Dictionary<string, int> granted = new();

    // Returns false, having warned, when more copies arrive than the family has tiers. That means
    // the pool and the tier table disagree, not that the player did anything wrong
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
