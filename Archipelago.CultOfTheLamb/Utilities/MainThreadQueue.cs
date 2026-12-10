using System;
using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb;

// Queue of work that must run on Unity's main thread
// The websocket thread enqueues, and the plugin's Update drains it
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
                Log.LogError($"[AP] Queued main-thread work failed: {e}");
            }
        }
    }
}
