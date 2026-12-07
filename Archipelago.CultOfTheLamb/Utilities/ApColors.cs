using Archipelago.MultiClient.Net.Enums;
using UnityEngine;

namespace Archipelago.CultOfTheLamb;

// The mod's notification colours, as Color32 for the glow tint and as hex for colour tags in
// message text, kept together so the two can't drift apart. The glow and the text colour are
// set separately, so one popup can show both an item's type and a player's name.
internal static class ApColors
{
    // Named by what each colour means, not by the colour, so a tweak never leaves a constant
    // called Yellow that holds pink. Hues sit next to the game's own teal and red, lightened so
    // item names read on the dark banner. Each hex string colours text and its Color32 the glow,
    // so the two must change together.

    // Traps, and bad news like a Death Link
    internal const string TrapHex = "#ec4a35";

    // Other players' names, info and warnings, catch-up batches
    internal const string InfoHex = "#ea4cc6";

    // Useful items
    internal const string UsefulHex = "#38b4e6";

    // Checks you send. No item type uses it, so a send never looks like a receive
    internal const string SentHex = "#2fdcb3";

    // Progression items
    internal const string ProgressionHex = "#bf4ae6";

    // Filler items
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

    // What kind of item this is, from the server's own flags, so a player can tell a Bishop's
    // Domain from a bundle at a glance. A trap can be flagged progression too, and the trap is the
    // thing worth warning about, so it wins.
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

    // Wraps text in a TMP colour tag.
    internal static string Tint(string text, string hex) =>
        $"<color={hex}>{Sanitize(text)}</color>";

    // Player, item and location names all come from the multiworld and are arbitrary text. TMP
    // starts reading a tag at '<' wherever it appears, so a name containing "</color>" would
    // close our tag early and leak its formatting into the rest of the popup. Anything that
    // leaves the '<' in place still opens a tag, a zero width space in front of it included,
    // so the character itself has to go. '[' is inert to TMP, keeps the name the same length,
    // and is ASCII, which matters because every other string this mod shows is ASCII too and
    // a character the game's font has no glyph for would render as a box.
    internal static string Sanitize(string text) =>
        string.IsNullOrEmpty(text) || text.IndexOf('<') < 0 ? text : text.Replace('<', '[');
}
