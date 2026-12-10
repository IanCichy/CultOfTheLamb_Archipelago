namespace Archipelago.CultOfTheLamb.Services;

// The tarot collection's storage, DataManager.PlayerFoundTrinkets.
// Read on every call. DataManager is replaced across save loads.
// Stateless. The plugin builds one while disconnected for SettleIfOwed.
internal class TarotCollectionBacking : IManagedBacking<TarotCards.Card>
{
    internal const string Key = "tarot";

    // Tarot rows can also sit under a bare "saveN" key with no collection prefix.
    // They're still read and returned.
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
