// Word highlight (one layer of the 6-layer highlight spec): the word
// the player points at, #5666F0 at 0.30, text color kept.

using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace TransPeek.FastRead;

internal static class WordHighlight
{
    // One highlighter per text surface (a highlighter belongs to a
    // single TextBlock — each view creates its own instance).
    public static TextHighlighter Create() => new()
    {
        Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(0x4D, 0x56, 0x66, 0xF0)),
        Foreground = null,
    };

    // Char range of one word inside a unit text built by joining words
    // with single spaces (slides and lines both join that way — the
    // same sum the pivot offset uses in RsvpEngine).
    public static (int Start, int Length) Range(IReadOnlyList<string> words, int wordIndex)
    {
        if (wordIndex < 0 || wordIndex >= words.Count)
            return (0, 0);
        var start = 0;
        for (var i = 0; i < wordIndex; i++)
            start += words[i].Length + 1;
        return (start, words[wordIndex].Length);
    }

    // Apply the range (an empty range clears the highlight).
    public static void Apply(TextHighlighter highlighter, (int Start, int Length) range)
    {
        highlighter.Ranges.Clear();
        if (range.Length > 0)
            highlighter.Ranges.Add(new TextRange { StartIndex = range.Start, Length = range.Length });
    }
}
