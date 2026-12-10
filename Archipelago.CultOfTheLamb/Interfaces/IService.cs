namespace Archipelago.CultOfTheLamb;

// A game system that runs for one session and catches up on what happened while disconnected.
// Catch-up can read the game's save, but not anything Archipelago granted.
// Services register in order on connect, before ProcessQueue grants the item replay.
interface IService
{
    public void Register();

    public void Unregister();
}
