namespace Archipelago.CultOfTheLamb.Console;

// Events for connect, disconnect and reconnect, separate from ArchipelagoClient.
// The connect panel raises connect and disconnect. MenuDisconnectPatch also raises disconnect.
public static class ArchipelagoConsoleCommand
{
    public delegate void ArchipelagoCommandCalled(string url, int port, string slot, string password);
    public static event ArchipelagoCommandCalled OnArchipelagoCommandCalled;

    public delegate void ArchipelagoDisconnectCommandCalled();
    public static event ArchipelagoDisconnectCommandCalled OnArchipelagoDisconnectCommandCalled;

    public delegate void ArchipelagoReconnectCommandCalled();
    public static event ArchipelagoReconnectCommandCalled OnArchipelagoReconnectCommandCalled;

    public static void Connect(string url, int port, string slot, string password)
    {
        OnArchipelagoCommandCalled?.Invoke(url, port, slot, password);
    }

    public static void Disconnect()
    {
        OnArchipelagoDisconnectCommandCalled?.Invoke();
    }

    public static void Reconnect()
    {
        OnArchipelagoReconnectCommandCalled?.Invoke();
    }
}
