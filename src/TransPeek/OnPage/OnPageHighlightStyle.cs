// Highlight-colors settings, read live at draw time (bước 5):
// the overlay asks for each layer's color + shown flag when it
// draws, so a change in Settings takes effect on the next redraw
// without a restart (spec §3). A bad hex (only possible by editing
// settings.json by hand) falls back to the layer's default color.
// Opacity is fixed per layer (fills 0.30, underline + line solid)
// and is applied by the caller, never stored.

using Color = Windows.UI.Color;

namespace TransPeek.OnPage;

public static class OnPageHighlightStyle
{
    // The preset swatches (spec §1): the 6 layer colors in spec row
    // order (Underline, Line, Word, Sentence, Paragraph, Block).
    // Underline and Word share one color, so the preset row shows
    // two identical swatches by design.
    public static readonly string[] PresetHexes =
        ["#5666F0", "#8CBFFF", "#5666F0", "#ABB3FE", "#FFC2D1", "#BFF2B3"];

    // Layer colors (opaque here — the caller applies the layer's
    // alpha: fills 0.30, underline + line solid).
    public static Color UnderlineColor => ColorOf(App.Settings.HighlightUnderlineHex, 0x56, 0x66, 0xF0);
    public static Color LineColor => ColorOf(App.Settings.HighlightLineHex, 0x8C, 0xBF, 0xFF);
    public static Color WordColor => ColorOf(App.Settings.HighlightWordHex, 0x56, 0x66, 0xF0);
    public static Color SentenceColor => ColorOf(App.Settings.HighlightSentenceHex, 0xAB, 0xB3, 0xFE);
    public static Color ParagraphColor => ColorOf(App.Settings.HighlightParagraphHex, 0xFF, 0xC2, 0xD1);
    public static Color BlockColor => ColorOf(App.Settings.HighlightBlockHex, 0xBF, 0xF2, 0xB3);

    public static bool UnderlineShown => App.Settings.HighlightUnderlineShown;
    public static bool LineShown => App.Settings.HighlightLineShown;
    public static bool WordShown => App.Settings.HighlightWordShown;
    public static bool SentenceShown => App.Settings.HighlightSentenceShown;
    public static bool ParagraphShown => App.Settings.HighlightParagraphShown;
    public static bool BlockShown => App.Settings.HighlightBlockShown;

    // Which unit the vertical bar follows ("Sentence" / "Paragraph" /
    // "Block"); anything else (a hand-edited file) falls back to
    // Sentence, per spec §4.
    public static string LineFollows => App.Settings.HighlightLineFollows switch
    {
        "Paragraph" => "Paragraph",
        "Block" => "Block",
        _ => "Sentence",
    };

    public static bool HideWhileScrolling => App.Settings.HighlightHideWhileScrolling;

    // A #RRGGBB string to a color (alpha 0xFF — the caller applies
    // the layer's alpha). A bad value falls back to the given default
    // (r, g, b) instead of throwing.
    public static Color ColorOf(string? hex, byte r, byte g, byte b)
    {
        if (!string.IsNullOrWhiteSpace(hex))
        {
            var text = hex.Trim();
            if (text.StartsWith('#'))
                text = text[1..];
            if (text.Length == 6
                && byte.TryParse(text[..2], System.Globalization.NumberStyles.HexNumber, null, out var parsedR)
                && byte.TryParse(text[2..4], System.Globalization.NumberStyles.HexNumber, null, out var parsedG)
                && byte.TryParse(text[4..6], System.Globalization.NumberStyles.HexNumber, null, out var parsedB))
            {
                return Color.FromArgb(0xFF, parsedR, parsedG, parsedB);
            }
        }
        return Color.FromArgb(0xFF, r, g, b);
    }

    // The #RRGGBB text of a color (for the hex label in Settings —
    // always 6 digits, upper case, with the leading #).
    public static string HexOf(Color color)
        => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
}
