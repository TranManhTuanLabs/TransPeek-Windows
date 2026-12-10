// Word matching between the spoken text and the UIA probe (on-page
// highlight): the two sides split words differently, so an exact
// compare never matches. The spoken text splits on whitespace, so
// punctuation stays attached ("ca:", "nghĩa,"); UIA splits it off
// ("ca" ":") and also returns empty words for the spaces/newlines
// between lines. Matching runs on NORMALIZED token streams — each
// word contributes its core (letters/digits only) plus its
// leading/trailing punctuation as separate tokens, so spoken "ca:"
// and probed "ca" ":" become the same stream ["ca", ":"] — while an
// empty UIA word contributes nothing and is skipped. Company log
// #331: 46x "align no match" — spoken "ca:" never matched probed
// "ca" ":", so the scroll re-probe stayed hidden forever. Lives in
// Core so the test project can pin it — the session (WinUI) only
// calls it.
//
// Limit, noted not fixed: the frame mapping is still index-based
// (spoken word i -> probe word offset+i), so a punctuation split
// inside a sentence shifts the word fill by one word after it — the
// sentence fill still lands on the right sentence, and the align
// succeeding at all is what this fix is for.

namespace TransPeek.Core.ContinuousListen;

public static class ProbeWordAlign
{
    // The core of a word: letters/digits only — the part that
    // survives both tokenizers. Empty for punctuation-only words
    // (":", "-", ".") and for UIA's empty space words ("").
    public static string Core(string word)
    {
        var chars = new char[word.Length];
        var n = 0;
        foreach (var c in word)
        {
            if (char.IsLetterOrDigit(c))
                chars[n++] = c;
        }
        return new string(chars, 0, n);
    }

    // One normalized token: the matchable piece + the original word
    // it came from (for mapping the match back to probe indices).
    private sealed record Token(string Text, int WordIndex);

    // Normalize a word list into a token stream: each word gives its
    // core (when it has one) plus each leading/trailing punctuation
    // char as its own token, in order. A punctuation-only word is one
    // token as-is; an empty/whitespace word gives nothing.
    private static List<Token> Normalize(IReadOnlyList<string> words)
    {
        var tokens = new List<Token>();
        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i].Trim();
            if (word.Length == 0)
                continue;
            var first = -1;
            var last = -1;
            for (var k = 0; k < word.Length; k++)
            {
                if (char.IsLetterOrDigit(word[k]))
                {
                    if (first < 0)
                        first = k;
                    last = k;
                }
            }
            if (first < 0)
            {
                tokens.Add(new Token(word, i));
                continue;
            }
            // Leading/trailing punctuation, one token per char — a
            // space inside the run is not a token (a provider can glue
            // a list marker to the first word, "• Kiểm" in Word: the
            // space between marker and word must not break the run).
            for (var k = 0; k < first; k++)
            {
                if (!char.IsWhiteSpace(word[k]))
                    tokens.Add(new Token(word[k].ToString(), i));
            }
            var core = Core(word);
            if (core.Length > 0)
                tokens.Add(new Token(core, i));
            for (var k = last + 1; k < word.Length; k++)
            {
                if (!char.IsWhiteSpace(word[k]))
                    tokens.Add(new Token(word[k].ToString(), i));
            }
        }
        return tokens;
    }

    // Match `wordCount` spoken words from `spokenStart` against probe
    // words at or after `probeStart` (original indices), on the
    // normalized streams. Returns the matched probe span — the start
    // word index and the word index just past the last matched word —
    // or null when the run appears nowhere.
    private static (int Start, int End)? MatchRun(
        List<Token> spokenTokens, int spokenStart, int wordCount,
        List<Token> probeTokens, int probeStart)
    {
        var sBegin = spokenTokens.FindIndex(t => t.WordIndex >= spokenStart);
        if (sBegin < 0)
            return null;
        var sEnd = sBegin;
        while (sEnd < spokenTokens.Count && spokenTokens[sEnd].WordIndex < spokenStart + wordCount)
            sEnd++;
        var runLength = sEnd - sBegin;
        if (runLength == 0)
            return null;
        var pBegin = probeTokens.FindIndex(t => t.WordIndex >= probeStart);
        if (pBegin < 0)
            return null;
        for (var q = pBegin; q + runLength <= probeTokens.Count; q++)
        {
            var ok = true;
            for (var k = 0; k < runLength; k++)
            {
                if (!string.Equals(spokenTokens[sBegin + k].Text, probeTokens[q + k].Text, StringComparison.OrdinalIgnoreCase))
                {
                    ok = false;
                    break;
                }
            }
            if (ok)
                return (probeTokens[q].WordIndex, probeTokens[q + runLength - 1].WordIndex + 1);
        }
        return null;
    }

    // Find where the spoken words begin in the probed words: the first
    // `take` spoken words must match at some probe offset, and the
    // next `verify` spoken words must follow immediately after (0 =
    // no verify — Start trusts the first run alone, TryAlignProbe
    // does not). Returns the probe word index of the first matched
    // word, or -1.
    public static int FindOffset(
        IReadOnlyList<string> spokenWords, IReadOnlyList<string> probeWords,
        int take, int verify)
    {
        if (take <= 0)
            return -1;
        var spokenTokens = Normalize(spokenWords);
        var probeTokens = Normalize(probeWords);
        var first = MatchRun(spokenTokens, 0, take, probeTokens, 0);
        if (first is null)
            return -1;
        if (verify > 0)
        {
            var next = MatchRun(spokenTokens, take, verify, probeTokens, first.Value.End);
            if (next is null)
                return -1;
        }
        return first.Value.Start;
    }

    // Strong same-paragraph signal for the scroll re-show gate: a
    // run of `runLength` consecutive spoken words, in order, inside
    // the probed words — first at the currently spoken word (the
    // most discriminating run: a different paragraph essentially
    // never holds the exact words being spoken right now, in
    // order), then anywhere in the spoken text. Returns the probe
    // word index of the run, or -1. Replaces SharesAnyWord (one
    // shared word core — common words like "các"/"và" appear in
    // every paragraph, so it washed the wrong paragraph after a
    // scroll; company log #338: 48x block-only vs 9x re-shown).
    public static int FindStrongMatch(
        IReadOnlyList<string> spokenWords, int pointerWordIndex,
        IReadOnlyList<string> probeWords, int runLength = 5)
    {
        if (spokenWords.Count == 0 || probeWords.Count == 0)
            return -1;
        var spokenTokens = Normalize(spokenWords);
        var probeTokens = Normalize(probeWords);
        var run = Math.Min(runLength, spokenWords.Count);
        if (run < 2)
            return -1;
        // Run at the pointer first (clamped so the run fits).
        var at = Math.Clamp(pointerWordIndex, 0, Math.Max(0, spokenWords.Count - run));
        var found = MatchRun(spokenTokens, at, run, probeTokens, 0);
        if (found is not null)
            return found.Value.Start;
        // Then any run of the same length in the spoken text.
        for (var start = 0; start + run <= spokenWords.Count; start++)
        {
            if (start == at)
                continue;
            found = MatchRun(spokenTokens, start, run, probeTokens, 0);
            if (found is not null)
                return found.Value.Start;
        }
        return -1;
    }
}
