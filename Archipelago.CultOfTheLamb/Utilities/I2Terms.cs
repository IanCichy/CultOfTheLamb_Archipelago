using System;
using I2.Loc;

namespace Archipelago.CultOfTheLamb;

// Registers localization terms at runtime so mod text can go through game UI that only accepts an
// I2 key: NotificationCentre.PlayGenericNotification(locKey, flair), ObjectivesData.GroupId, and
// Objectives_Custom.Text (which looks up "Objectives/Custom/{CustomQuestType}"). I2 returns null
// for an unregistered term and does not fall back to the key (LocalizationManager.cs:1019), so raw
// English renders blank. The key is the caller's, since the two callers use different schemes.
internal static class I2Terms
{
    // False early in startup and briefly during some scene loads, so callers should retry.
    internal static bool Ready =>
        LocalizationManager.Sources != null
        && LocalizationManager.Sources.Count > 0
        && LocalizationManager.Sources[0] != null;

    // Re-registering an existing key overwrites the translation, which is how a live progress
    // counter updates. False if I2 wasn't ready or the term couldn't be created.
    internal static bool Register(string key, string text)
    {
        if (string.IsNullOrEmpty(key) || !Ready)
        {
            return false;
        }

        var source = LocalizationManager.Sources[0];

        // SaveSource is false so our terms don't land in the game's shipped localization asset.
        var termData = source.GetTermData(key) ?? source.AddTerm(key, eTermType.Text, SaveSource: false);
        if (termData == null)
        {
            return false;
        }

        // Leaving the other languages null renders blank for anyone not playing in English.
        for (var i = 0; i < termData.Languages.Length; i++)
        {
            termData.SetTranslation(i, text);
        }

        return true;
    }

    // Diagnostics only. Comparing this against what was registered is the one thing that separates
    // "the term never landed" from a UI fault, and both look identical in game.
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
