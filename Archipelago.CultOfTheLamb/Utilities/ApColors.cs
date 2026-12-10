using Archipelago.MultiClient.Net.Enums;
using UnityEngine;

namespace Archipelago.CultOfTheLamb;

// AP colors by meaning, as Color32 for popup glows and hex for text tags.
// A popup's glow and its text are tinted separately.
internal static class ApColors
{
    // Named by meaning, not hue.
    // Lightened from the game's teal and red. Item names stay readable on the dark banner.

    // Traps, and bad news like a Death Link
    internal const string TrapHex = "#ec4a35";

    // Other players' names, info and warnings, catch-up batches
    internal const string InfoHex = "#ea4cc6";

    internal const string UsefulHex = "#38b4e6";

    // Checks you send. No item type uses it.
    internal const string SentHex = "#2fdcb3";

    internal const string ProgressionHex = "#bf4ae6";

    internal const string FillerHex = "#e9bd3a";

    internal static readonly Color32 Trap = new(0xEC, 0x4A, 0x35, 0xFF);
    internal static readonly Color32 Info = new(0xEA, 0x4C, 0xC6, 0xFF);
    internal static readonly Color32 Useful = new(0x38, 0xB4, 0xE6, 0xFF);
    internal static readonly Color32 Sent = new(0x2F, 0xDC, 0xB3, 0xFF);
    internal static readonly Color32 Progression = new(0xBF, 0x4A, 0xE6, 0xFF);
    internal static readonly Color32 Filler = new(0xE9, 0xBD, 0x3A, 0xFF);

    private enum ItemKind
    {
        Trap,
        Progression,
        Useful,
        Filler,
    }

    // A trap that is also flagged progression counts as a trap.
    private static ItemKind KindOf(ItemFlags flags)
    {
        if (flags.HasFlag(ItemFlags.Trap))
        {
            return ItemKind.Trap;
        }

        if (flags.HasFlag(ItemFlags.Advancement))
        {
            return ItemKind.Progression;
        }

        if (flags.HasFlag(ItemFlags.NeverExclude))
        {
            return ItemKind.Useful;
        }

        return ItemKind.Filler;
    }

    internal static Color32 ForItem(ItemFlags flags) => KindOf(flags) switch
    {
        ItemKind.Trap => Trap,
        ItemKind.Progression => Progression,
        ItemKind.Useful => Useful,
        _ => Filler,
    };

    internal static string HexForItem(ItemFlags flags) => KindOf(flags) switch
    {
        ItemKind.Trap => TrapHex,
        ItemKind.Progression => ProgressionHex,
        ItemKind.Useful => UsefulHex,
        _ => FillerHex,
    };

    internal static string Tint(string text, string hex) =>
        $"<color={hex}>{Sanitize(text)}</color>";

    // Swaps '<' for '['. A player or item name can't open or close a TMP tag.
    // '[' keeps the length and the game's font always has it.
    internal static string Sanitize(string text) =>
        string.IsNullOrEmpty(text) || text.IndexOf('<') < 0 ? text : text.Replace('<', '[');
}
