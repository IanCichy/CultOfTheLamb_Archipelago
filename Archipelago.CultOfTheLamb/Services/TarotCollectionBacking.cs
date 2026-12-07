namespace Archipelago.CultOfTheLamb.Services;

// PlayerFoundTrinkets is read on every call, never captured, because DataManager is replaced
// across save loads. Stateless, so the plugin can build one while disconnected for SettleIfOwed.
internal class TarotCollectionBacking : IManagedBacking<TarotCards.Card>
{
    internal const string Key = "tarot";

    // Tarot rows can also sit under a bare "saveN" key with no collection prefix, and are still
    // read so those players get their cards back.
    internal const string LegacyKey = "save";

    internal const string Noun = "tarot card";

    public bool IsAvailable => DataManager.Instance?.PlayerFoundTrinkets != null;

    public bool Contains(TarotCards.Card value) =>
        DataManager.Instance?.PlayerFoundTrinkets?.Contains(value) == true;

    public bool Add(TarotCards.Card value)
    {
        var found = DataManager.Instance?.PlayerFoundTrinkets;
        if (found == null || found.Contains(value))
        {
            return false;
        }

        found.Add(value);
        return true;
    }

    public bool Remove(TarotCards.Card value) =>
        DataManager.Instance?.PlayerFoundTrinkets?.Remove(value) == true;
}
