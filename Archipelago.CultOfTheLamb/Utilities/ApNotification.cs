using System;
using System.Collections.Generic;
using UnityEngine;

namespace Archipelago.CultOfTheLamb;

// PlayGenericNotification takes an I2 key, not display text, and I2 returns null for an
// unregistered term (LocalizationManager.cs:1019). So each message is registered as a term first.
internal static class ApNotification
{
    // NotificationStylePatch tells our popups apart by this, since Configure only sees the key.
    internal const string TermPrefix = "Archipelago/Runtime/";

    private static readonly Dictionary<string, string> registeredTerms = new();

    // Queued, because the game silently drops notifications while the HUD is hidden or
    // NotificationsEnabled is off, which is exactly when checks fire. A null glow keeps the
    // default info color.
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

    // Configure is handed only the key, so this is how the color reaches the patch. Bounded by
    // the distinct messages in a session, so it is never evicted.
    private static readonly Dictionary<string, Color32> keyGlows = new();

    private static readonly HashSet<string> rainbowKeys = new();

    internal static bool IsRainbow(string key) => key != null && rainbowKeys.Contains(key);

    internal static Color32? GlowFor(string key) =>
        key != null && keyGlows.TryGetValue(key, out var color) ? color : null;

    // One per frame, because firing several into NotificationCentre in the same frame makes them
    // collide instead of queueing on screen.
    internal static void Flush()
    {
        if (pending.Count == 0)
        {
            return;
        }

        if (!CanShowNow())
        {
            LogDeferralOnce();
            return;
        }

        var next = pending.Peek();

        var key = RegisterTerm(next.Text);
        if (key == null)
        {
            // Localization isn't up yet, so leave it queued.
            return;
        }

        pending.Dequeue();

        // Recorded before the popup is asked for, since Configure runs inside that call.
        if (next.Glow.HasValue)
        {
            keyGlows[key] = next.Glow.Value;
        }

        if (next.Rainbow)
        {
            rainbowKeys.Add(key);
        }

        // Reads the term back out of I2. An empty or mangled read-back means the popup is drawn
        // blank and the fault is term registration, not anything upstream.
        var readBack = I2Terms.Read(key);
        var matches = string.Equals(readBack, next.Text, StringComparison.Ordinal);
        Log.LogInfo($"[AP] Notification -> \"{Oneline(next.Text)}\" (key {key}, "
            + $"{pending.Count} still queued). I2 read-back "
            + (matches ? "OK." : $"MISMATCH: \"{Oneline(readBack)}\"."));

        deferralLogged = false;
        NotificationCentre.Instance.PlayGenericNotification(key, next.Flair);
    }

    private static bool deferralLogged;

    // All three conditions make PlayGenericNotification a silent no-op that the game never
    // reports. Logged once per stall.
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

    // A wrapped log line is hard to grep.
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

    // Null means localization isn't up yet. The key is derived from the text so the same message
    // reuses one term.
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
