using System.Collections.Generic;
using Archipelago.MultiClient.Net;

namespace Archipelago.CultOfTheLamb.Services;

// Always on service that sends each hub's Discovered check
internal class HubDiscoveryService : IService
{
    private readonly ArchipelagoSession session;
    private readonly Dictionary<FollowerLocation, long> discoveryLocationIdByHub;

    // List of named items to "ignore" since there is nothing to grant
    private static readonly HashSet<string> HubFoundItems = new()
    {
        "Pilgrim's Passage Found",
        "Spore Grotto Found",
        "Smuggler's Sanctuary Found",
        "Midas's Cave Found",
    };

    // Discovered checks sent this session
    private readonly HashSet<long> discoverySent = new();

    internal HubDiscoveryService(ArchipelagoSession session, IReadOnlyDictionary<string, object> slotData)
    {
        this.session = session;
        discoveryLocationIdByHub = ParseHubDiscovery(slotData);
    }

    public void Register()
    {
    }

    public void Unregister()
    {
    }

    internal bool TryApplyItem(string itemName) => itemName != null && HubFoundItems.Contains(itemName);

    // Read from the save each time so hubs found while disconnected still send
    internal void Tick()
    {
        var discovered = SaveSlot.IsLoaded ? DataManager.Instance?.DiscoveredLocations : null;
        if (discovered == null || discoverySent.Count == discoveryLocationIdByHub.Count)
        {
            return;
        }

        foreach (var hub in discoveryLocationIdByHub)
        {
            if (discovered.Contains(hub.Key) && discoverySent.Add(hub.Value))
            {
                CheckSender.Send(session, hub.Value);
            }
        }
    }

    private static Dictionary<FollowerLocation, long> ParseHubDiscovery(
        IReadOnlyDictionary<string, object> slotData)
    {
        var result = new Dictionary<FollowerLocation, long>();
        foreach (var entry in SlotData.ParseIdMap(slotData, "hubDiscoveryLocations", optional: true))
        {
            if (System.Enum.TryParse(entry.Key, out FollowerLocation location))
            {
                result[location] = entry.Value;
            }
            else
            {
                Log.LogWarning($"[AP] Unknown hub location '{entry.Key}' in slot data.");
            }
        }

        return result;
    }
}
