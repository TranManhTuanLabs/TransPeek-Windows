// Unified token map (SwiftRead, step 4 — branch feature/wordplayer-tokenize).
// One index from a word to every unit it belongs to (slide / phrase /
// line / sentence), replacing the four scattered lookups that used to
// live in different places (RsvpEngine.SlideIndexForWord, the view
// model's PhraseIndexForWord / LineIndexForWord, and no sentence
// lookup at all). The map is built next to the old paths — nothing
// uses it yet; the WordPlayer step migrates call sites onto it.

namespace TransPeek.Core.FastRead;

/// <summary>One unit's word range: first word index + word count.</summary>
public sealed record TokenRange(int StartWordIndex, int WordCount);

/// <summary>The tokenized text as one map: the word list (shared
/// with RsvpDocument) plus the word range of every slide, phrase,
/// line and sentence. Each unit list partitions the words exactly
/// once, in order — so every word belongs to exactly one unit of
/// each kind, and lookups agree with the old scattered maps.</summary>
public sealed record TokenIndexMap(
    IReadOnlyList<string> Words,
    IReadOnlyList<TokenRange> Slides,
    IReadOnlyList<TokenRange> Phrases,
    IReadOnlyList<TokenRange> Lines,
    IReadOnlyList<TokenRange> Sentences)
{
    public int TotalWords => Words.Count;

    /// <summary>Index of the slide containing the given word.</summary>
    public int SlideIndexForWord(int wordIndex) => UnitIndexForWord(Slides, wordIndex);

    /// <summary>Index of the phrase containing the given word.</summary>
    public int PhraseIndexForWord(int wordIndex) => UnitIndexForWord(Phrases, wordIndex);

    /// <summary>Index of the line containing the given word.</summary>
    public int LineIndexForWord(int wordIndex) => UnitIndexForWord(Lines, wordIndex);

    /// <summary>Index of the sentence containing the given word.</summary>
    public int SentenceIndexForWord(int wordIndex) => UnitIndexForWord(Sentences, wordIndex);

    /// <summary>Word range of the given slide (clamped).</summary>
    public TokenRange SlideRange(int slideIndex) => RangeAt(Slides, slideIndex);

    /// <summary>Word range of the given phrase (clamped).</summary>
    public TokenRange PhraseRange(int phraseIndex) => RangeAt(Phrases, phraseIndex);

    /// <summary>Word range of the given line (clamped).</summary>
    public TokenRange LineRange(int lineIndex) => RangeAt(Lines, lineIndex);

    /// <summary>Word range of the given sentence (clamped).</summary>
    public TokenRange SentenceRange(int sentenceIndex) => RangeAt(Sentences, sentenceIndex);

    // The unit containing a word: the last unit starting at or before
    // it — the same rule the view model's PhraseIndexForWord /
    // LineIndexForWord used, and equal to the slide containment check
    // on a valid partition (units cover every word exactly once).
    private int UnitIndexForWord(IReadOnlyList<TokenRange> units, int wordIndex)
    {
        if (units.Count == 0 || Words.Count == 0)
            return 0;
        wordIndex = Math.Clamp(wordIndex, 0, Words.Count - 1);
        var found = 0;
        for (var i = 0; i < units.Count; i++)
        {
            if (units[i].StartWordIndex > wordIndex)
                break;
            found = i;
        }
        return found;
    }

    // A unit's range, clamped to the list (empty list -> an empty range).
    private static TokenRange RangeAt(IReadOnlyList<TokenRange> units, int index)
        => units.Count == 0
            ? new TokenRange(0, 0)
            : units[Math.Clamp(index, 0, units.Count - 1)];
}
