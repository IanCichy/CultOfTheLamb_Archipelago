using System;
using System.Collections.Generic;
using UnityEngine;

namespace Archipelago.CultOfTheLamb;

// Queues and shows the mod's popups through the game's notification UI.
// PlayGenericNotification takes an I2 key. Each message is registered as a term first.
internal static class ApNotification
{
    // Marks our popups' keys for NotificationStylePatch.
    internal const string TermPrefix = "Archipelago/Runtime/";

    private static readonly Dictionary<string, string> registeredTerms = new();

    // Queues a popup. A null glow keeps the default info color.
    internal static void Show(
        string text,
        NotificationBase.Flair flair = NotificationBase.Flair.None,
        Color32? glow = null,
        bool rainbow = false)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        pending.Enqueue(new PendingNotification
        {
            Text = text, Flair = flair, Glow = glow, Rainbow = rainbow,
        });
        Flush();
    }

    // Glow color per term key, read by NotificationStylePatch. Configure only gets the key.
    private static readonly Dictionary<string, Color32> keyGlows = new();

    private static readonly HashSet<string> rainbowKeys = new();

    internal static bool IsRainbow(string key) => key != null && rainbowKeys.Contains(key);

    internal static Color32? GlowFor(string key) =>
        key != null && keyGlows.TryGetValue(key, out var color) ? color : null;

    // Shows the next queued popup, one per frame.
    // Several fired in the same frame collide instead of queueing on screen.
    internal static void Flush()
    {
        if (pending.Count == 0)
        {
            return;
        }

        // The game drops popups while notifications are disabled or the HUD is hidden
        if (!CanShowNow())
        {
            LogDeferralOnce();
            return;
        }

        var next = pending.Peek();

        var key = RegisterTerm(next.Text);
        if (key == null)
        {
            // Localization isn't up yet. Stays queued.
            return;
        }

        pending.Dequeue();

        // Set before the popup is asked for. Configure runs inside that call.
        if (next.Glow.HasValue)
        {
            keyGlows[key] = next.Glow.Value;
        }

        if (next.Rainbow)
        {
            rainbowKeys.Add(key);
        }

        // A read-back that doesn't match means term registration failed, not the UI.
        var readBack = I2Terms.Read(key);
        var matches = string.Equals(readBack, next.Text, StringComparison.Ordinal);
        Log.LogInfo($"[AP] Notification -> \"{Oneline(next.Text)}\" (key {key}, "
            + $"{pending.Count} still queued). I2 read-back "
            + (matches ? "OK." : $"MISMATCH: \"{Oneline(readBack)}\"."));

        deferralLogged = false;
        NotificationCentre.Instance.PlayGenericNotification(key, next.Flair);
    }

    private static bool deferralLogged;

    // Logs why popups are being held, once per stall.
    private static void LogDeferralOnce()
    {
        if (deferralLogged)
        {
            return;
        }

        deferralLogged = true;

        string reason;
        if (NotificationCentre.Instance == null)
        {
            reason = "no NotificationCentre yet";
        }
        else if (!NotificationCentre.NotificationsEnabled)
        {
            reason = "notifications are disabled";
        }
        else
        {
            reason = "the HUD is hidden";
        }

        Log.LogInfo($"[AP] Holding {pending.Count} notification(s) - {reason}. They'll show "
            + "when the game is willing.");
    }

    // Flattens text onto one log line.
    private static string Oneline(string text) =>
        text == null ? "<null>" : text.Replace("\n", " | ");

    private static bool CanShowNow()
    {
        if (NotificationCentre.Instance == null)
        {
            return false;
        }

        if (!NotificationCentre.NotificationsEnabled)
        {
            return false;
        }

        var hud = HUD_Manager.Instance;
        return hud == null || !hud.Hidden;
    }

    private struct PendingNotification
    {
        internal string Text;
        internal NotificationBase.Flair Flair;
        internal Color32? Glow;
        internal bool Rainbow;
    }

    private static readonly Queue<PendingNotification> pending = new();

    // Returns the term key, or null if localization isn't up yet.
    // The same text always reuses one key.
    private static string RegisterTerm(string text)
    {
        if (registeredTerms.TryGetValue(text, out var existingKey))
        {
            return existingKey;
        }

        var key = TermPrefix + text.GetHashCode().ToString("X8");
        if (!I2Terms.Register(key, text))
        {
            return null;
        }

        registeredTerms[text] = key;
        return key;
    }
}
