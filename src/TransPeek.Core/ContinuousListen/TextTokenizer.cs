// Shared word tokenizer for the on-page highlight (bước 2–3).
// One split rule for every consumer (segmenter, cluster detector,
// sentence map) so word indices agree across them. Splits on
// char.IsWhiteSpace — the same rule RsvpEngine.SplitWords uses, so
// the word list matches TokenIndexMap.Words exactly (a unit test
// pins that). Carries each word's line + char offset, which the
// cluster detector (bước 3) needs for line-break / indent rules.

namespace TransPeek.Core.ContinuousListen;

/// <summary>One word with where it sits in the text: its char
/// offset, its source line, and whether that line is indented (tab
/// or 2+ leading spaces — 1 space does not count, spec §3).</summary>
public sealed record TextWord(string Text, int StartCharIndex, int LineIndex, bool LineIsIndented);

public static class TextTokenizer
{
    // Split text into words, tracking line index + char offset per
    // word. Lines break on '\n' (a CRLF's '\r' is whitespace, so it
    // never lands inside a word).
    public static IReadOnlyList<TextWord> Tokenize(string? text)
    {
        var words = new List<TextWord>();
        if (string.IsNullOrEmpty(text))
            return words;
        var lineIndex = 0;
        var lineIsIndented = IsIndentedLine(text, 0);
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '\n')
            {
                lineIndex++;
                lineIsIndented = IsIndentedLine(text, i + 1);
                i++;
                continue;
            }
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }
            var start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]))
                i++;
            words.Add(new TextWord(text[start..i], start, lineIndex, lineIsIndented));
        }
        return words;
    }

    // A line is indented when it starts with a tab, or with 2+
    // spaces (spec §3 — 1 space is ordinary spacing, not an indent).
    private static bool IsIndentedLine(string text, int lineStart)
    {
        if (lineStart >= text.Length)
            return false;
        if (text[lineStart] == '\t')
            return true;
        var spaces = 0;
        var j = lineStart;
        while (j < text.Length && text[j] == ' ')
        {
            spaces++;
            j++;
        }
        return spaces >= 2;
    }
}
