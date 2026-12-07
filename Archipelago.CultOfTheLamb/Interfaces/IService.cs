namespace Archipelago.CultOfTheLamb;

// A game system active for the length of a session, which can also catch up on anything that
// happened while disconnected. Catch-up can read the game's save, but must not read anything
// Archipelago granted. Services register one after another on connect, before any items are
// applied. ArchipelagoItemLogicController only queues the server's item replay in Register, and
// the items are granted later in ProcessQueue.
interface IService
{
    public void Register();

    public void Unregister();
}
