using Archipelago.MultiClient.Net.Enums;
using UnityEngine;

namespace Archipelago.CultOfTheLamb;

// Color32 for the glow tint and hex for text tags, kept together so they can't drift. Glow and
// text are set separately, so one popup can show an item's type and a player's name.
internal static class ApColors
{
    // Named by meaning, not hue, so a tweak never leaves Yellow holding pink. Lightened from the
    // game's teal and red so item names read on the dark banner.

    // Traps, and bad news like a Death Link
    internal const string TrapHex = "#ec4a35";

    // Other players' names, info and warnings, catch-up batches
    internal const string InfoHex = "#ea4cc6";

    internal const string UsefulHex = "#38b4e6";

    // Checks you send. No item type uses it, so a send never looks like a receive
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

    // A trap can be flagged progression too, and the trap is worth warning about, so it wins.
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

    // Multiworld names are arbitrary text, and TMP opens a tag at any '<', so "</color>" in a name
    // would close ours early. '[' is inert to TMP, keeps the length, and is ASCII, which the
    // game's font always has a glyph for.
    internal static string Sanitize(string text) =>
        string.IsNullOrEmpty(text) || text.IndexOf('<') < 0 ? text : text.Replace('<', '[');
}
