using System;
using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb;

// Runs work on Unity's main thread that was handed over from the websocket thread. Teardown
// reaches into save data, and collections like PlayerFoundTrinkets are plain Lists the main thread
// iterates, so writing from a socket callback can throw mid-enumeration.
internal static class MainThreadQueue
{
    private static readonly Queue<Action> pending = new();

    internal static void Enqueue(Action work)
    {
        if (work == null)
        {
            return;
        }

        lock (pending)
        {
            pending.Enqueue(work);
        }
    }

    internal static void Drain()
    {
        while (true)
        {
            Action work;
            lock (pending)
            {
                if (pending.Count == 0)
                {
                    return;
                }

                work = pending.Dequeue();
            }

            try
            {
                work();
            }
            catch (Exception e)
            {
                // Never let one failed item stop the rest of the queue.
                Log.LogError($"[AP] Queued main-thread work failed: {e}");
            }
        }
    }
}
