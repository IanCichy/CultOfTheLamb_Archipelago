using System;
using I2.Loc;

namespace Archipelago.CultOfTheLamb;

// Registers I2 localization terms at runtime for game UI that only takes a key.
// Used for popups (PlayGenericNotification) and quest log text (ObjectivesData, Objectives_Custom).
// I2 returns null for an unknown key and raw text renders blank (LocalizationManager :1019).
internal static class I2Terms
{
    // False early in startup and briefly during some scene loads. Callers retry.
    internal static bool Ready =>
        LocalizationManager.Sources != null
        && LocalizationManager.Sources.Count > 0
        && LocalizationManager.Sources[0] != null;

    // Re-registering a key overwrites its text. That's how a live progress counter updates.
    // False if I2 isn't ready or the term couldn't be created.
    internal static bool Register(string key, string text)
    {
        if (string.IsNullOrEmpty(key) || !Ready)
        {
            return false;
        }

        var source = LocalizationManager.Sources[0];

        // Keeps our terms out of the game's shipped localization asset
        var termData = source.GetTermData(key) ?? source.AddTerm(key, eTermType.Text, SaveSource: false);
        if (termData == null)
        {
            return false;
        }

        // Every language gets the text. A null language renders blank.
        for (var i = 0; i < termData.Languages.Length; i++)
        {
            termData.SetTranslation(i, text);
        }

        return true;
    }

    // Diagnostics only. Tells a term that never registered apart from a UI fault.
    internal static string Read(string key)
    {
        try
        {
            return LocalizationManager.GetTranslation(key, true, 0, true, false, null, null, true);
        }
        catch (Exception e)
        {
            return $"<lookup threw: {e.Message}>";
        }
    }
}
