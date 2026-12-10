// Sentence clusters (bước 3 on-page highlight): group a
// paragraph's sentences into clusters by paragraph breaks — a blank
// line, a single line break, or an indented next sentence (spec §3).
// A cluster is the group of sentences around the current one with no
// paragraph boundary between them. A block with no boundary inside
// has exactly one cluster (the whole block) — the overlay then draws
// no cluster fill at all (the block fill covers it, spec §3).

using TransPeek.Core.FastRead;

namespace TransPeek.Core.ContinuousListen;

public static class SentenceClusters
{
    // Group the map's sentences into clusters (word ranges). The
    // clusters partition the sentences exactly once, in order.
    public static IReadOnlyList<TokenRange> ClusterRanges(string text, TokenIndexMap map)
    {
        var tokens = TextTokenizer.Tokenize(text);
        var sentences = map.Sentences;
        if (sentences.Count == 0 || tokens.Count == 0)
            return [];
        var clusters = new List<TokenRange>();
        var clusterStart = 0;
        for (var i = 1; i < sentences.Count; i++)
        {
            if (StartsNewCluster(text, tokens, sentences[i - 1], sentences[i]))
            {
                clusters.Add(RangeOf(sentences, clusterStart, i - 1));
                clusterStart = i;
            }
        }
        clusters.Add(RangeOf(sentences, clusterStart, sentences.Count - 1));
        return clusters;
    }

    // A sentence starts a new cluster when a paragraph boundary sits
    // between it and the previous sentence: it begins on a different
    // source line (a blank line or a single line break — both count),
    // or the gap before it begins with a tab / holds 2+ spaces (an
    // indented next sentence, even mid-line). One space between
    // sentences is ordinary spacing, not a boundary.
    private static bool StartsNewCluster(
        string text, IReadOnlyList<TextWord> tokens, TokenRange previous, TokenRange next)
    {
        var previousLast = tokens[previous.StartWordIndex + previous.WordCount - 1];
        var nextFirst = tokens[next.StartWordIndex];
        if (nextFirst.LineIndex != previousLast.LineIndex)
            return true;
        var gapStart = previousLast.StartCharIndex + previousLast.Text.Length;
        var gapEnd = nextFirst.StartCharIndex;
        if (gapStart < 0 || gapEnd < gapStart || gapEnd > text.Length)
            return false;
        var gap = text[gapStart..gapEnd];
        if (gap.StartsWith('\t'))
            return true;
        var spaces = 0;
        foreach (var c in gap)
        {
            if (c == ' ')
            {
                spaces++;
                if (spaces >= 2)
                    return true;
            }
            else
            {
                spaces = 0;
            }
        }
        return false;
    }

    // The word range covering sentences [first..last] (inclusive).
    private static TokenRange RangeOf(IReadOnlyList<TokenRange> sentences, int first, int last)
    {
        var start = sentences[first].StartWordIndex;
        var end = sentences[last].StartWordIndex + sentences[last].WordCount;
        return new TokenRange(start, end - start);
    }
}
